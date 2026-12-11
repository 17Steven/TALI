using Tali.Mobile.Models;

internal static class FinancialReportRegression
{
    public static void Run(Action<bool, string> check)
    {
        MovimientoFinanciero Row(DateTime date, decimal amount, string type = "Ingreso") => new() { Fecha = date, Monto = amount, Tipo = type };
        var date = new DateTime(2026, 12, 10);
        var rows = new List<MovimientoFinanciero>
        {
            Row(date.AddDays(-1),100), Row(date.AddHours(23).AddMinutes(59),40), Row(date,15,"Egreso"),
            Row(date.AddDays(1),70), Row(new DateTime(2026,12,1),25), Row(new DateTime(2026,11,30),30),
            Row(new DateTime(2027,1,1),500), Row(new DateTime(2025,12,31),80),
            new() { Fecha=date,Monto=999,Estado="Cancelado" }, new() { Fecha=date,Monto=999,DeletedAtUtc=DateTime.UtcNow }
        };
        var daily=FinancialReport.Create(rows,FinancialPeriod.Day,date);
        check(daily.Income==40 && daily.Expenses==15 && daily.Balance==25 && daily.Count==2,"daily includes whole movement date, excluding canceled/deleted rows");
        var month=FinancialReport.Create(rows,FinancialPeriod.Month,date);
        check(month.Income==235 && month.Expenses==15 && month.Buckets.Count==31,"monthly excludes previous month and next year and retains empty days");
        var year=FinancialReport.Create(rows,FinancialPeriod.Year,date);
        check(year.Income==265 && year.Buckets.Count==12,"annual income and twelve monthly buckets exclude other years");
        var week=FinancialReport.Create(rows,FinancialPeriod.Week,date);
        check(week.Start==new DateTime(2026,12,7) && week.End==new DateTime(2026,12,14) && week.Income==210 && week.Buckets.Count==7,"weekly uses Monday through Sunday and exact exclusive end");
        var sunday=FinancialReport.Create(rows,FinancialPeriod.Week,new DateTime(2026,12,13));
        check(sunday.Start==week.Start,"Sunday remains in the same calendar week");
        var crossYear=FinancialReport.Create(rows,FinancialPeriod.Week,new DateTime(2027,1,1));
        check(crossYear.Start==new DateTime(2026,12,28) && crossYear.End==new DateTime(2027,1,4) && crossYear.Income==500,"week crosses year boundary without losing January movements");
        var leap=FinancialReport.Create([Row(new DateTime(2024,2,29),12)],FinancialPeriod.Month,new DateTime(2024,2,2));
        check(leap.Buckets.Count==29 && leap.Income==12,"leap-year February includes the 29th");
        var empty=FinancialReport.Create([],FinancialPeriod.Month,date);
        check(empty.Count==0 && empty.Balance==0 && empty.Buckets.Count==31,"empty period returns zero totals and all calendar buckets");
        var history=FinancialReport.Create(rows,FinancialPeriod.History,date);
        check(history.Income==845 && history.Expenses==15 && history.Buckets.Count==3,"historical includes all years and annual chart buckets");
        foreach(var period in Enum.GetValues<FinancialPeriod>())
        {
            var report=FinancialReport.Create(rows,period,date);
            check(report.Buckets.Sum(x=>x.Income)==report.Income && report.Buckets.Sum(x=>x.Expenses)==report.Expenses && report.Buckets.Sum(x=>x.Balance)==report.Balance,"chart/detail reconcile exactly with totals for "+period);
        }
        var loss=FinancialReport.Create([Row(date,0.10m),Row(date,0.30m,"Egreso")],FinancialPeriod.Day,date);
        check(loss.Balance==-0.20m,"negative balance preserves decimal precision instead of clamping money");
        var snapshot=rows.Select(x=>(x.Fecha,x.Monto,x.Estado,x.DeletedAtUtc)).ToArray();
        FinancialReport.Create(rows,FinancialPeriod.Year,date);
        check(snapshot.SequenceEqual(rows.Select(x=>(x.Fecha,x.Monto,x.Estado,x.DeletedAtUtc))),"reporting never mutates business movements");
    }
}
