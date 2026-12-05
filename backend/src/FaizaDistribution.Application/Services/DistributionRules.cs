namespace FaizaDistribution.Application;

/// <summary>Количества: базовая единица товара, три знака после запятой.</summary>
public static class Quantity
{
    public const decimal Max = 999_999_999_999.999m;

    public static bool IsValid(decimal value) => value > 0 && value <= Max && decimal.Round(value, 3) == value;
    public static bool IsValidOrZero(decimal value) => value == 0 || IsValid(value);

    /// <summary>
    /// Пересчёт количества упаковок в базовые единицы. Коэффициент базовой единицы равен 1.
    /// Результат должен оставаться точным до 0,001, иначе пересчёт отклоняется, а не округляется молча.
    /// </summary>
    public static decimal ToBase(decimal unitQuantity, decimal factor)
    {
        if (!IsValid(unitQuantity) || factor <= 0) throw new BusinessException("Проверьте количество и единицу измерения.", 400);
        var result = unitQuantity * factor;
        if (decimal.Round(result, 3) != result || result > Max) throw new BusinessException("Количество нельзя точно пересчитать в базовые единицы.", 400);
        return result;
    }

    /// <summary>Сумма строки: цена за базовую единицу × количество − скидка, до копеек (банковское округление не используется).</summary>
    public static decimal LineAmount(decimal quantity, decimal price, decimal discountPercent) =>
        decimal.Round(quantity * price * (100m - discountPercent) / 100m, 2, MidpointRounding.AwayFromZero);
}

/// <summary>Остаток партии, доступный для подбора резерва.</summary>
public sealed record StockCandidate(long BalanceId, long LotId, DateOnly? ExpiryDate, DateTime ReceivedAt, decimal Available);

public sealed record StockPick(long BalanceId, long LotId, decimal Quantity);

public static class StockAllocator
{
    /// <summary>
    /// FEFO: первыми уходят партии с ближайшим сроком годности, партии без срока — после них по дате поступления (FIFO).
    /// Просроченные на дату отгрузки партии не подбираются. Если товара не хватает, возвращается null: частичного
    /// резерва без явного решения пользователя не бывает.
    /// </summary>
    public static IReadOnlyList<StockPick>? Allocate(IEnumerable<StockCandidate> candidates, decimal required, DateOnly shipDate, string strategy = "fefo")
    {
        if (!Quantity.IsValid(required)) throw new BusinessException("Проверьте количество.", 400);
        var usable = candidates.Where(c => c.Available > 0 && (c.ExpiryDate is null || c.ExpiryDate >= shipDate));
        var ordered = strategy == "fifo"
            ? usable.OrderBy(c => c.ReceivedAt).ThenBy(c => c.BalanceId)
            : usable.OrderBy(c => c.ExpiryDate is null).ThenBy(c => c.ExpiryDate).ThenBy(c => c.ReceivedAt).ThenBy(c => c.BalanceId);
        var picks = new List<StockPick>();
        var left = required;
        foreach (var c in ordered)
        {
            if (left == 0) break;
            var take = Math.Min(left, c.Available);
            picks.Add(new StockPick(c.BalanceId, c.LotId, take));
            left -= take;
        }
        return left == 0 ? picks : null;
    }
}

/// <summary>Допустимые переходы состояний документов дистрибуции. Всё, чего нет в таблице, запрещено.</summary>
public static class DocumentStates
{
    static readonly Dictionary<string, Dictionary<string, string[]>> Map = new()
    {
        ["purchase_request"] = new()
        {
            ["draft"] = ["submitted", "cancelled"], ["submitted"] = ["approved", "rejected"], ["approved"] = ["ordered", "cancelled"],
        },
        ["purchase_order"] = new()
        {
            ["draft"] = ["confirmed", "cancelled"], ["confirmed"] = ["partially_received", "received", "cancelled"],
            ["partially_received"] = ["partially_received", "received", "closed"], ["received"] = ["closed"],
        },
        ["sales_order"] = new()
        {
            ["draft"] = ["confirmed", "cancelled"], ["confirmed"] = ["reserved", "cancelled"],
            ["reserved"] = ["picking", "cancelled", "confirmed"], ["picking"] = ["partially_shipped", "shipped", "reserved"],
            ["partially_shipped"] = ["partially_shipped", "shipped", "closed"], ["shipped"] = ["delivered", "closed"],
            ["delivered"] = ["closed"],
        },
        ["trip"] = new()
        {
            ["planned"] = ["loading", "cancelled"], ["loading"] = ["in_progress", "planned", "cancelled"], ["in_progress"] = ["completed"],
        },
        ["campaign"] = new()
        {
            ["planned"] = ["active", "cancelled"], ["active"] = ["completed", "cancelled"],
        },
        ["maintenance"] = new() { ["planned"] = ["done", "cancelled"] },
    };

    public static bool CanMove(string document, string from, string to) =>
        Map.TryGetValue(document, out var states) && states.TryGetValue(from, out var next) && next.Contains(to);

    public static void Require(string document, string from, string to)
    {
        if (!CanMove(document, from, to)) throw new BusinessException($"Переход документа из состояния «{from}» в «{to}» запрещён.", 409);
    }

    /// <summary>Статус заказа поставщику после приёмки: всё заказанное принято или отклонено — «received».</summary>
    public static string PurchaseStatus(IEnumerable<(decimal Ordered, decimal Received, decimal Rejected)> lines)
    {
        var list = lines.ToList();
        if (list.All(l => l.Received + l.Rejected >= l.Ordered)) return "received";
        return list.Any(l => l.Received + l.Rejected > 0) ? "partially_received" : "confirmed";
    }

    public static string SalesStatusAfterShipment(IEnumerable<(decimal Ordered, decimal Shipped)> lines) =>
        lines.All(l => l.Shipped >= l.Ordered) ? "shipped" : "partially_shipped";
}

public static class TripRules
{
    /// <summary>Перегруз запрещён: вес отгрузок рейса не может превышать грузоподъёмность автомобиля.</summary>
    public static bool Fits(decimal capacityKg, decimal loadKg) => capacityKg > 0 && loadKg <= capacityKg;

    /// <summary>Охлаждаемый и замороженный товар можно везти только рефрижератором.</summary>
    public static bool ConditionAllowed(bool refrigerated, IEnumerable<string> storageConditions) =>
        refrigerated || storageConditions.All(c => c == "dry");
}

/// <summary>Результат кампании. Показатели считаются только при достаточных данных и описанной методике.</summary>
public sealed record CampaignEffect(bool Sufficient, string Method, decimal CampaignSales, decimal BaselineSales, decimal? Uplift, decimal Expenses, decimal? Roi, string? Reason);

public static class CampaignRules
{
    public const string Method = "Сравнение подтверждённых продаж бренда за период кампании с таким же по длине периодом до неё; ROI = (прирост продаж − расходы) / расходы. Валовая маржа не учитывается: закупочная себестоимость в расчёт не входит.";

    public static CampaignEffect Evaluate(decimal campaignSales, decimal baselineSales, int baselineDeliveries, decimal confirmedExpenses, bool finished)
    {
        string? reason = !finished ? "Кампания ещё не завершена."
            : baselineDeliveries < 5 ? "Мало продаж в базовом периоде (нужно не меньше 5 доставок)."
            : baselineSales <= 0 ? "Нет продаж бренда в базовом периоде."
            : confirmedExpenses <= 0 ? "Нет подтверждённых расходов кампании."
            : null;
        if (reason is not null) return new(false, Method, campaignSales, baselineSales, null, confirmedExpenses, null, reason);
        var uplift = campaignSales - baselineSales;
        return new(true, Method, campaignSales, baselineSales, uplift, confirmedExpenses, decimal.Round((uplift - confirmedExpenses) / confirmedExpenses, 4), null);
    }
}
