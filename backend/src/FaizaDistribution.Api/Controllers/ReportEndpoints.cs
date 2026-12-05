using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Globalization;
using System.Text;
using static FaizaDistribution.Application.Texts;
namespace FaizaDistribution.Api;

public sealed class ReportFilters
{
    public long CashboxId {get;set;}
    public DateOnly From {get;set;}
    public DateOnly To {get;set;}
    public string? Type {get;set;}
    public string? Status {get;set;}
    public long? CategoryId {get;set;}
    public long? CounterpartyId {get;set;}
    public string? Q {get;set;}
    public string? Sort {get;set;}
    public int? Page {get;set;}
    public int? PageSize {get;set;}
}

public static class ReportEndpoints
{
    private const int MaxExportRows=10000;
    public static void MapReports(this WebApplication app)
    {
        var group=app.MapGroup("/api/reports").RequireAuthorization();
        foreach(var format in new[]{"pdf","csv"})group.MapGet("/branch."+format,async(long branchId,DateOnly from,DateOnly to,CashDb db,HttpContext ctx,Audit audit,IPdfReport pdf,ICashboxAccess access,IBalanceService balances)=>
        {
            ValidatePeriod(from,to);
            var branch=await db.Branches.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==branchId,ctx.RequestAborted);
            if(branch is null)return Results.NotFound();
            var allowed=await access.AllowedCashboxes(ctx.UserId(),ctx.RequestAborted);
            var boxes=await db.Cashboxes.AsNoTracking().Where(x=>x.BranchId==branchId&&allowed.Contains(x.Id)).Select(x=>new{x.Id,x.Name,x.Code}).ToListAsync(ctx.RequestAborted);
            if(boxes.Count==0)return Results.Forbid();
            var boxIds=boxes.Select(x=>x.Id).ToArray();
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ctx.RequestAborted);
            var query=db.Operations.AsNoTracking().Where(x=>boxIds.Contains(x.CashboxId)&&x.Status=="posted"&&x.Date>=from&&x.Date<=to);
            var count=await query.CountAsync(ctx.RequestAborted);
            if(count>MaxExportRows)throw TooManyRows();
            var rows=await query.OrderBy(x=>x.Date).ThenBy(x=>x.PostingSeq).ThenBy(x=>x.Id).ToListAsync(ctx.RequestAborted);
            var total=await balances.PeriodAsync(boxIds,from,to,ctx.RequestAborted);var names=boxes.ToDictionary(x=>x.Id,x=>x.Name);
            var lines=WithActivations(total,rows.Select(x=>new ReportLine(x.DocumentNumber??T("Операция №{0}",x.Id),x.Date,$"{x.CashboxNameSnapshot??names[x.CashboxId]}: {x.Description}",x.Type,x.Amount,x.CounterpartyNameSnapshot,null,x.Status)));
            var organization=await db.Organizations.AsNoTracking().SingleAsync(ctx.RequestAborted);
            var bytes=pdf.Generate(organization.Name,organization.Currency,T("Отчёт по филиалу"),T("{0} · {1} — {2} · {3} операций",branch.Name,D(from),D(to),count),lines,total.Opening);
            await audit.Add(ctx.UserId(),format=="csv"?"report_exported":"pdf_exported","branch_report",branchId,new{from,to,count,boxIds});
            await tx.CommitAsync(ctx.RequestAborted);
            return format=="csv"?LinesCsv("Faiza-Branch-Report.csv",lines):Results.File(bytes,"application/pdf","Faiza-Branch-Report.pdf");
        });
        foreach(var format in new[]{"pdf","csv"})group.MapGet("/transfers."+format,async(HttpContext ctx,CashDb db,Audit audit,IPdfReport pdf,ICashboxAccess access,long? cashboxId,DateOnly? from,DateOnly? to)=>
        {
            if(from.HasValue&&to.HasValue&&from>to)throw new BusinessException("Укажите корректный период.",400);
            var allowed=await access.AllowedCashboxes(ctx.UserId(),ctx.RequestAborted);
            if(!ctx.User.IsInRole("admin")&&!cashboxId.HasValue)throw new BusinessException("Выберите доступную кассу.",400);
            if(cashboxId.HasValue)await access.Require(ctx.UserId(),cashboxId.Value,ctx.RequestAborted);
            var query=db.Transfers.AsNoTracking().Where(x=>allowed.Contains(x.SourceCashboxId)&&allowed.Contains(x.TargetCashboxId)&&(!cashboxId.HasValue||x.SourceCashboxId==cashboxId||x.TargetCashboxId==cashboxId)&&(!from.HasValue||x.Date>=from)&&(!to.HasValue||x.Date<=to));
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ctx.RequestAborted);
            var count=await query.CountAsync(ctx.RequestAborted);
            if((long)count*2>MaxExportRows)throw TooManyRows();
            var transfers=await query.OrderBy(x=>x.Date).ThenBy(x=>x.Id).ToListAsync(ctx.RequestAborted);
            var ids=transfers.Select(x=>x.Id).ToArray();
            var operations=await db.Operations.AsNoTracking().Where(x=>x.TransferId.HasValue&&ids.Contains(x.TransferId.Value)).ToListAsync(ctx.RequestAborted);
            var boxes=await db.Cashboxes.AsNoTracking().Where(x=>allowed.Contains(x.Id)).Select(x=>new{x.Id,x.Name}).ToDictionaryAsync(x=>x.Id,x=>x.Name,ctx.RequestAborted);
            var lines=new List<ReportLine>(transfers.Count*2);
            foreach(var transfer in transfers)
            {
                var source=operations.FirstOrDefault(x=>x.TransferId==transfer.Id&&x.Type=="expense");
                var target=operations.FirstOrDefault(x=>x.TransferId==transfer.Id&&x.Type=="income");
                if(source is null||target is null)throw new BusinessException(T("У перевода №{0} отсутствуют связанные кассовые операции.",transfer.Id),409);
                var sourceName=source.CashboxNameSnapshot??boxes.GetValueOrDefault(transfer.SourceCashboxId,T("Касса №{0}",transfer.SourceCashboxId));
                var targetName=target.CashboxNameSnapshot??boxes.GetValueOrDefault(transfer.TargetCashboxId,T("Касса №{0}",transfer.TargetCashboxId));
                lines.Add(new(source.DocumentNumber??T("РКО перевода №{0}",transfer.Id),transfer.Date,$"{sourceName} → {targetName}: {transfer.Description}","expense",transfer.Amount));
                lines.Add(new(target.DocumentNumber??T("ПКО перевода №{0}",transfer.Id),transfer.Date,$"{sourceName} → {targetName}: {transfer.Description}","income",transfer.Amount));
            }
            var organization=await db.Organizations.AsNoTracking().SingleAsync(ctx.RequestAborted);
            var subtitle=T("{0} — {1} · {2} переводов",from is {} start?D(start):T("начало"),to is {} end?D(end):T("сегодня"),count);
            var bytes=pdf.Generate(organization.Name,organization.Currency,T("Отчёт по межкассовым переводам"),subtitle,lines,balances:false);
            await audit.Add(ctx.UserId(),format=="csv"?"report_exported":"pdf_exported","transfer_report",null,new{cashboxId,from,to,count});
            await tx.CommitAsync(ctx.RequestAborted);
            return format=="csv"?LinesCsv("Faiza-Transfers.csv",lines):Results.File(bytes,"application/pdf","Faiza-Transfers.pdf");
        });
        foreach(var format in new[]{"pdf","csv"})group.MapGet("/settlements."+format,async([AsParameters]SettlementFilter f,CashDb db,HttpContext ctx,Audit audit,IPdfReport pdf,ICashboxAccess access)=>
        {
            var date=f.Date();var query=f.Apply(db.Settlements,await BranchScope.Allowed(ctx,db,access)).Include(x=>x.Counterparty).Include(x=>x.Branch).Include(x=>x.Responsible);
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ctx.RequestAborted);
            var count=await query.CountAsync(ctx.RequestAborted);
            if(count>MaxExportRows)throw TooManyRows();
            var rows=await query.OrderBy(x=>x.DueDate).ThenBy(x=>x.Id).ToListAsync(ctx.RequestAborted);
            var lines=rows.Select(x=>new ReportLine(
                T("ЗД №{0}",x.Id),x.DueDate,
                T("{0} {1}; статус: {2}; всего: {3}; оплачено: {4}; остаток: {5}",Basis(x.BasisType),x.BasisReference,SettlementStatus(x.Status),N(x.TotalAmount),N(x.PaidAmount),N(x.TotalAmount-x.PaidAmount)),
                x.Direction=="receivable"?"income":"expense",x.TotalAmount-x.PaidAmount,x.CounterpartyNameSnapshot??x.Counterparty.Name)).ToList();
            var organization=await db.Organizations.AsNoTracking().SingleAsync(ctx.RequestAborted);
            var bytes=pdf.Generate(organization.Name,organization.Currency,T("Отчёт по взаиморасчётам"),T("По состоянию на {0} · {1} записей",D(date),count),lines,balances:false);
            await audit.Add(ctx.UserId(),format=="csv"?"report_exported":"pdf_exported","settlement_report",null,new{f.CounterpartyId,f.Direction,f.Status,f.Q,f.OverdueOnly,f.BranchId,f.ResponsibleId,date,count});
            await tx.CommitAsync(ctx.RequestAborted);
            if(format=="csv")return Csv.File("Faiza-Settlements.csv",[T("Задолженность"),T("Контрагент"),T("Направление"),T("Основание"),T("Сумма"),T("Оплачено"),T("Остаток"),T("Состояние"),T("Срок"),T("Филиал"),T("Ответственный")],
                rows.Select(x=>new object?[]{x.Id,x.CounterpartyNameSnapshot??x.Counterparty.Name,T(x.Direction=="receivable"?"К получению":"К оплате"),Basis(x.BasisType)+" "+x.BasisReference,x.TotalAmount,x.PaidAmount,x.TotalAmount-x.PaidAmount,SettlementStatus(x.Status),x.DueDate,x.Branch?.Name,x.Responsible?.FullName}));
            return Results.File(bytes,"application/pdf","Faiza-Settlements.pdf");
        }).RequireAuthorization(new AuthorizeAttribute{Roles="admin,accountant,manager,auditor"});
        group.MapGet("/settlements",async([AsParameters]SettlementFilter f,CashDb db,HttpContext ctx,ICashboxAccess access,int? page,int? pageSize)=>
        {
            var date=f.Date();var query=f.Apply(db.Settlements,await BranchScope.Allowed(ctx,db,access));
            var totals=await query.GroupBy(_=>1).Select(g=>new
            {
                receivableTotal=g.Where(x=>x.Direction=="receivable").Sum(x=>x.TotalAmount),
                receivablePaid=g.Where(x=>x.Direction=="receivable").Sum(x=>x.PaidAmount),
                receivableRemaining=g.Where(x=>x.Direction=="receivable").Sum(x=>x.TotalAmount-x.PaidAmount),
                receivableOverdue=g.Where(x=>x.Direction=="receivable"&&(x.Status=="open"||x.Status=="partially_paid")&&x.DueDate<date).Sum(x=>x.TotalAmount-x.PaidAmount),
                payableTotal=g.Where(x=>x.Direction=="payable").Sum(x=>x.TotalAmount),
                payablePaid=g.Where(x=>x.Direction=="payable").Sum(x=>x.PaidAmount),
                payableRemaining=g.Where(x=>x.Direction=="payable").Sum(x=>x.TotalAmount-x.PaidAmount),
                payableOverdue=g.Where(x=>x.Direction=="payable"&&(x.Status=="open"||x.Status=="partially_paid")&&x.DueDate<date).Sum(x=>x.TotalAmount-x.PaidAmount)
            }).SingleOrDefaultAsync(ctx.RequestAborted)??new
            {
                receivableTotal=0m,receivablePaid=0m,receivableRemaining=0m,receivableOverdue=0m,
                payableTotal=0m,payablePaid=0m,payableRemaining=0m,payableOverdue=0m
            };
            var total=await query.CountAsync(ctx.RequestAborted);var currentPage=Math.Clamp(page??1,1,1000000);var size=Math.Clamp(pageSize??100,1,500);
            var items=await query.OrderBy(x=>x.DueDate).ThenBy(x=>x.Id).Skip((currentPage-1)*size).Take(size)
                .Select(ApiEndpoints.SettlementRow(date))
                .ToListAsync(ctx.RequestAborted);
            return Results.Ok(new{asOf=date,page=currentPage,pageSize=size,total,summary=totals,items});
        }).RequireAuthorization(new AuthorizeAttribute{Roles="admin,accountant,manager,auditor"});
        group.MapGet("/cashbook",async([AsParameters]ReportFilters f,HttpContext ctx,CashDb db,ICashboxAccess access,IBalanceService balances)=>
        {
            Validate(f);await access.Require(ctx.UserId(),f.CashboxId,ctx.RequestAborted);
            if(f.Type!=null||f.CategoryId.HasValue||f.CounterpartyId.HasValue||!string.IsNullOrEmpty(f.Q)||f.Status is "all" or "draft")throw new BusinessException("Кассовая книга включает все проведённые документы за период. Для дополнительных фильтров используйте журнал операций.",400);
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ctx.RequestAborted);
            var period=await balances.PeriodAsync([f.CashboxId],f.From,f.To,ctx.RequestAborted);
            var opening=period.Opening;var activationAmount=period.Activation;
            var activationDate=period.Activations.Count>0?period.Activations[0].Date:DateOnly.MaxValue;
            var ledger=Filtered(db,f,true);
            var total=await ledger.CountAsync(ctx.RequestAborted);var page=Math.Clamp(f.Page??1,1,1000000);var size=Math.Clamp(f.PageSize??15,1,100);
            var rows=await ledger.OrderBy(x=>x.Date).ThenBy(x=>x.PostingSeq).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).Select(x=>new {
                x.Id,x.Date,x.DocumentNumber,x.Description,counterparty=x.Counterparty==null?null:x.CounterpartyNameSnapshot??x.Counterparty.Name,x.Type,x.Amount,
                balance=opening+(x.Date>=activationDate?activationAmount:0m)+db.Operations.Where(p=>p.CashboxId==f.CashboxId&&p.Status=="posted"&&p.Date>=f.From&&(p.Date<x.Date || p.Date==x.Date&&(p.PostingSeq<x.PostingSeq || p.PostingSeq==x.PostingSeq&&p.Id<=x.Id))).Sum(p=>p.Type=="income"?p.Amount:-p.Amount)
            }).ToListAsync(ctx.RequestAborted);
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Ok(new {page,pageSize=size,total,opening,income=period.Income,expense=period.Expense,activationAmount,closing=period.Closing,items=rows});
        });
        group.MapGet("/cash.csv",async([AsParameters]ReportFilters f,CashDb db,HttpContext ctx,Audit audit,ICashboxAccess access,IBalanceService balances)=>
        {
            Validate(f);await access.Require(ctx.UserId(),f.CashboxId,ctx.RequestAborted);
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ctx.RequestAborted);
            var query=Filtered(db,f);var count=await query.CountAsync(ctx.RequestAborted);
            if(count>MaxExportRows)throw TooManyRows();
            var (income,expense)=await Totals(query,ctx.RequestAborted);
            var book=IsBook(f);var period=book?await balances.PeriodAsync([f.CashboxId],f.From,f.To,ctx.RequestAborted):null;var balance=period?.Opening??0m;var pending=new Queue<BalanceActivation>(period?.Activations??[]);
            ctx.Response.ContentType="text/csv; charset=utf-8";
            ctx.Response.Headers.ContentDisposition="attachment; filename=\"Faiza-Cash.csv\"";
            await ctx.Response.StartAsync(ctx.RequestAborted);
            await using var writer=new StreamWriter(ctx.Response.Body,new UTF8Encoding(true),4096,leaveOpen:true);
            await writer.WriteAsync(T("Дата;Номер;Тип;Содержание;Контрагент;Категория;Статус;Приход;Расход")+(book?T(";Остаток после операции"):"")+"\r\n");
            if(book)await writer.WriteAsync(";;;"+Cell(T("Остаток на начало"))+";;;;;;"+balance.ToString("0.00",CultureInfo.InvariantCulture)+"\r\n");
            var rows=Ordered(query,f.Sort).Include(x=>x.Counterparty).Include(x=>x.Category).AsAsyncEnumerable();
            async Task WriteActivations(DateOnly until)
            {
                while(pending.TryPeek(out var next)&&next.Date<=until)
                {
                    pending.Dequeue();balance+=next.Amount;
                    await writer.WriteAsync(Cell(D(next.Date))+";;;"+Cell(T("Ввод начального остатка"))+";;;;;;"+balance.ToString("0.00",CultureInfo.InvariantCulture)+"\r\n");
                }
            }
            await foreach(var row in rows.WithCancellation(ctx.RequestAborted))
            {
                await WriteActivations(row.Date);
                var line=string.Join(';',Cell(row.Date.ToString("dd.MM.yyyy")),Cell(row.DocumentNumber??T("Черновик №{0}",row.Id)),Cell(T(row.Type=="income"?"Приход":"Расход")),Cell(row.Description),Cell(row.CounterpartyNameSnapshot??row.Counterparty?.Name),Cell(row.CategoryNameSnapshot??row.Category.Name),Cell(T(row.Status=="posted"?"Проведено":"Черновик")),row.Type=="income"?row.Amount.ToString("0.00",CultureInfo.InvariantCulture):"",row.Type=="expense"?row.Amount.ToString("0.00",CultureInfo.InvariantCulture):"");
                if(book){balance+=Money.Signed(row.Type,row.Amount);line+=";"+balance.ToString("0.00",CultureInfo.InvariantCulture);}
                await writer.WriteAsync(line+"\r\n");
            }
            await WriteActivations(f.To);
            if(book)await writer.WriteAsync(";;;"+Cell(T("Итоги периода / остаток на конец"))+";;;;"+income.ToString("0.00",CultureInfo.InvariantCulture)+";"+expense.ToString("0.00",CultureInfo.InvariantCulture)+";"+balance.ToString("0.00",CultureInfo.InvariantCulture)+"\r\n");
            await writer.FlushAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(),"report_exported","report",null,new{f.CashboxId,f.From,f.To,count});
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Empty;
        });
        group.MapGet("/cash.pdf",async([AsParameters]ReportFilters f,CashDb db,HttpContext ctx,Audit audit,IPdfReport pdf,ICashboxAccess access,IBalanceService balances)=>
        {
            Validate(f);await access.Require(ctx.UserId(),f.CashboxId,ctx.RequestAborted);
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ctx.RequestAborted);
            var query=Filtered(db,f);var count=await query.CountAsync(ctx.RequestAborted);
            if(count>MaxExportRows)throw TooManyRows();
            var org=await db.Organizations.SingleAsync(ctx.RequestAborted);var box=await db.Cashboxes.SingleOrDefaultAsync(x=>x.Id==f.CashboxId,ctx.RequestAborted)??throw new KeyNotFoundException();
            var rows=await Ordered(query,f.Sort).Include(x=>x.Counterparty).ToListAsync(ctx.RequestAborted);
            var isBook=IsBook(f);
            var period=isBook?await balances.PeriodAsync([f.CashboxId],f.From,f.To,ctx.RequestAborted):null;
            var documents=rows.Select(x=>new ReportLine(x.DocumentNumber??T("Черновик №{0}",x.Id),x.Date,x.Description,x.Type,x.Amount,x.CounterpartyNameSnapshot??x.Counterparty?.Name,null,x.Status));
            var lines=period is null?documents.ToList():WithActivations(period,documents);
            var bytes=pdf.Generate(org.Name,org.Currency,T(isBook?"Учебная кассовая книга":"Отфильтрованный журнал операций"),T("{0} · {1} — {2} · Все найденные записи",box.Name,D(f.From),D(f.To)),lines,period?.Opening??0m,balances:isBook);
            await audit.Add(ctx.UserId(),"pdf_exported","report",null,new{f.CashboxId,f.From,f.To,count});
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.File(bytes,"application/pdf","Faiza-Cash.pdf");
        });
    }
    private static IResult LinesCsv(string name,IEnumerable<ReportLine> lines)=>Csv.File(name,[T("Дата"),T("Документ"),T("Основание"),T("Контрагент"),T("Приход"),T("Расход"),T("Остаток")],
        lines.Select(x=>new object?[]{x.Date,x.Number,x.Description,x.Counterparty,x.Type=="income"?x.Amount:null,x.Type=="expense"?x.Amount:null,x.Balance}));
    private static BusinessException TooManyRows()=>new(T("Экспорт ограничен {0} строками. Уточните период или фильтр.",MaxExportRows),413);
    private static string D(DateOnly date)=>date.ToString("dd.MM.yyyy",CultureInfo.InvariantCulture);
    private static string N(decimal value)=>value.ToString("N2",CultureInfo.GetCultureInfo("ru-RU"));
    private static string Basis(string code)=>T(code switch{"order"=>"Заказ","delivery"=>"Поставка","return"=>"Возврат","manual"=>"Вручную",_=>code});
    private static string SettlementStatus(string code)=>T(code switch{"open"=>"открыта","partially_paid"=>"частично оплачена","paid"=>"оплачена","cancelled"=>"отменена",_=>code});
    private static void Validate(ReportFilters f)
    {
        if(f.CashboxId<=0 || f.From==DateOnly.MinValue || f.From>f.To || f.To.DayNumber-f.From.DayNumber>3660)throw new BusinessException("Укажите кассу и корректный период (не более 10 лет).",400);
        if(f.Type is not (null or "income" or "expense") || f.Status is not (null or "all" or "draft" or "posted") || f.Sort is not (null or "amount_asc" or "amount_desc" or "date_asc" or "date_desc") || f.Q?.Length>1000 || f.Q?.Contains('\0')==true)
            throw new BusinessException("Некорректный фильтр операций.",400);
    }
    private static void ValidatePeriod(DateOnly from,DateOnly to)
    {
        if(from==DateOnly.MinValue||from>to||to.DayNumber-from.DayNumber>3660)
            throw new BusinessException("Укажите корректный период (не более 10 лет).",400);
    }
    private static IQueryable<CashOperation> Filtered(CashDb db,ReportFilters f,bool posted=false)=>db.Operations.AsNoTracking().Where(x=>x.CashboxId==f.CashboxId&&x.Date>=f.From&&x.Date<=f.To&&(posted?x.Status=="posted":f.Status=="all"||x.Status==(f.Status??"posted"))&&(f.Type==null||x.Type==f.Type)&&(!f.CategoryId.HasValue||x.CategoryId==f.CategoryId)&&(!f.CounterpartyId.HasValue||x.CounterpartyId==f.CounterpartyId)&&(string.IsNullOrEmpty(f.Q)||x.Description.Contains(f.Q)||(x.DocumentNumber??"").Contains(f.Q)));
    private static bool IsBook(ReportFilters f)=>f.Sort==null&&f.Type==null&&f.CategoryId==null&&f.CounterpartyId==null&&string.IsNullOrEmpty(f.Q)&&f.Status is null or "posted";
    private static IOrderedQueryable<CashOperation> Ordered(IQueryable<CashOperation> rows,string? sort)=>sort switch{"amount_asc"=>rows.OrderBy(x=>x.Amount).ThenBy(x=>x.Id),"amount_desc"=>rows.OrderByDescending(x=>x.Amount).ThenBy(x=>x.Id),"date_desc"=>rows.OrderByDescending(x=>x.Date).ThenByDescending(x=>x.Id),"date_asc"=>rows.OrderBy(x=>x.Date).ThenBy(x=>x.Id),_=>rows.OrderBy(x=>x.Date).ThenBy(x=>x.PostingSeq).ThenBy(x=>x.Id)};
    /// <summary>Добавляет ввод начального остатка в хронологический список и считает остаток после каждой строки.</summary>
    private static List<ReportLine> WithActivations(PeriodBalance period,IEnumerable<ReportLine> documents)
    {
        var balance=period.Opening;var result=new List<ReportLine>();var pending=new Queue<BalanceActivation>(period.Activations);
        void Activate(DateOnly until)
        {
            while(pending.TryPeek(out var next)&&next.Date<=until)
            {
                pending.Dequeue();balance+=next.Amount;
                result.Add(new("—",next.Date,T("Ввод начального остатка"),"opening",next.Amount,null,balance));
            }
        }
        foreach(var row in documents)
        {
            Activate(row.Date);balance+=Money.Signed(row.Type,row.Amount);
            result.Add(row with{Balance=balance});
        }
        Activate(DateOnly.MaxValue);
        return result;
    }
    private static async Task<(decimal Income,decimal Expense)> Totals(IQueryable<CashOperation> rows,CancellationToken cancellationToken)
    {
        var totals=await rows.GroupBy(_=>1).Select(group=>new
        {
            Income=group.Where(x=>x.Type=="income").Sum(x=>x.Amount),
            Expense=group.Where(x=>x.Type=="expense").Sum(x=>x.Amount)
        }).SingleOrDefaultAsync(cancellationToken);
        return(totals?.Income??0m,totals?.Expense??0m);
    }
    public static string Cell(string? text)
    {
        text??="";if(text.TrimStart().Length>0&&"=+-@\t\r\n".Contains(text.TrimStart()[0]) || text.Length>0&&"\t\r\n".Contains(text[0]))text="'"+text;
        return "\""+text.Replace("\"","\"\"")+"\"";
    }
}
