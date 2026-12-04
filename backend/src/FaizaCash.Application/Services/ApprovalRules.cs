namespace FaizaDistribution.Application;

/// <summary>
/// Двойное согласование (maker–checker). Согласования требует расходный документ на сумму не ниже порога
/// организации. Сторно (его создаёт бухгалтер с основанием) и стороны перевода порогом не проверяются.
/// Черновик, ожидание согласования и само согласование не создают движения денег — его создаёт только проведение.
/// </summary>
public static class ApprovalRules
{
    public const string Draft = "draft", Pending = "pending_approval", Approved = "approved", Rejected = "rejected", Posted = "posted";

    public static bool Required(decimal? threshold, string type, decimal amount, bool isReversal, long? transferId) =>
        threshold is > 0 && type == "expense" && !isReversal && transferId is null && amount >= threshold.Value;

    /// <summary>Документ можно провести: обычный черновик без порога или согласованный документ.</summary>
    public static bool CanPost(string status, bool required) => status == Approved || status == Draft && !required;

    /// <summary>Изменять и удалять можно черновик или отклонённый документ; изменение возвращает его в черновик.</summary>
    public static bool Editable(string status) => status is Draft or Rejected;

    /// <summary>Согласующий не может быть автором документа.</summary>
    public static bool CanDecide(Guid author, Guid approver) => author != approver;
}
