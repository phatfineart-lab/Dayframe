# Kiểm tra logic Phase 7 trên dữ liệu giả lập

Tạo thư mục `logic` trong bản sao thử của dự án, cùng cấp với `source`. Lưu hai khối dưới đây vào đúng tên file. Trên Windows với .NET 8, từ thư mục gốc của bản sao thử chạy lệnh sau.

```powershell
dotnet run --project logic/Probe.csproj -c Release
```

Chương trình tạo các đối tượng trong bộ nhớ. So sánh với [kết quả ban đầu](Windows.md#logic-results) và [tiêu chí của từng lỗi](../../05-QA-Phase7.md). Mã thoát 0 chỉ cho biết chương trình chạy xong. Hãy thêm assertion trực tiếp vào DayframeSmoke cho các trường hợp cần sửa.

## logic/Probe.csproj

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType><TargetFramework>net8.0-windows</TargetFramework><UseWPF>true</UseWPF><UseWindowsForms>true</UseWindowsForms><ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include="../source/Dayframe/Dayframe.csproj"/></ItemGroup>
</Project>
```

## logic/Program.cs

```csharp
using Dayframe;
var day=new DateTime(2026,12,15);
var now=day.AddHours(11);
ReminderItem Plan(int d) => new ReminderItem{Title="QA",Kind=ReminderKind.Subscription,ScheduleStart=day.AddDays(d).AddHours(9),Amount=100m,Currency="USD",Repeat=RepeatUnit.Monthly,BillingStatus=BillingStatus.Active,AlertDays=[7,3,1],AlertTime="09:00",AlertOnDue=true};
void Inspect(string name,ReminderItem item){
 var state=new AppState{Reminders=[item]};var today=TodayBuilder.Build(state,now); var ledger=SubscriptionLedger.Build(state.Reminders,now);
 var alerts=AlertDispatcher.Take(state.Reminders,now);
 Console.WriteLine($"{name}: status={ReminderSchedule.Status(item,now)} | attention={ReminderSchedule.NeedsAttention(item,now)} | Today={string.Join(", ",today.Reminders.Select(e=>e.SecondaryLine))} | notification={string.Join(", ",alerts.Select(a=>a.Message))} | upcoming charges={ledger.Upcoming.Count(e=>e.Kind==SubscriptionEntryKind.Renew)} | overdue={ledger.Overdue.Count} | monthly={ledger.Totals.FirstOrDefault()?.Monthly??0} | calendar={string.Join(", ",ReminderSchedule.InRange(item,day,day.AddDays(7)).Select(e=>e.Label))}");
}
var expired=Plan(26);expired.FixedCancelAt=day.AddDays(-1).AddHours(9);Inspect("Past cancel date",expired);
var canceled=Plan(5);canceled.FixedCancelAt=day.AddHours(9);SubscriptionLedger.SetBilling(canceled,BillingStatus.Cancelled,day); Inspect("Already cancelled today",canceled);
var paid=Plan(-1);SubscriptionLedger.SetBilling(paid,BillingStatus.Cancelled,day);Inspect("Cancelled today / renewal yesterday",paid);
var old=Plan(4);old.BillingStatus=null;old.AlertDays=null;Inspect("Phase 6 active",old);old.Enabled=false;Inspect("Phase 6 after Pause reminders",old);
var trial=Plan(3);trial.BillingStatus=BillingStatus.Trial;trial.TrialEndsAt=day.AddDays(22);Inspect("Trial date different from renewal",trial);SubscriptionLedger.MarkPaid(trial,now,100,"USD");Inspect("Trial after payment",trial);
var many=Plan(0);many.AlertDays=Enumerable.Range(1,70).ToList();for(int i=0;i<=3;i++){var sent=AlertDispatcher.Take([many],now.AddSeconds(i*30));Console.WriteLine($"70 offsets tick {i}: {sent.Count} alert(s), {many.AlertLog.Count} log entries");}
var oldDaily=Plan(-410);oldDaily.Repeat=RepeatUnit.Daily;var ledger=SubscriptionLedger.Build([oldDaily],now);Console.WriteLine($"Daily plan, 410 periods past: counted overdue={ledger.Overdue.Count} next30={ledger.Upcoming.Count} due={ledger.Totals.Single().DueSoon}");
var weekly=Plan(2);weekly.Repeat=RepeatUnit.Weekly;weekly.CancelBeforeDays=1;var events=SubscriptionLedger.Build([weekly],now).Upcoming;Console.WriteLine($"Weekly renewal, cancel 1d before: {events.Count(x=>x.Kind==SubscriptionEntryKind.Renew)} renewals, {events.Count(x=>x.Kind==SubscriptionEntryKind.CancelBy)} cancellations. Calendar contains {ReminderSchedule.InRange(weekly,day,day.AddDays(30)).Count(x=>x.IsCancellation)} cancellations.");
var unpaid=Plan(1);unpaid.Repeat=RepeatUnit.None;unpaid.Amount=null;var one=SubscriptionLedger.Build([unpaid],now);Console.WriteLine($"One-time charge, unknown price: missing={one.MissingAmount.Count} rows={one.Upcoming.Count}.");
var big=Plan(3);big.Amount=decimal.MaxValue;try{SubscriptionLedger.Build([big],now);}catch(Exception ex){Console.WriteLine("Large valid decimal as amount: "+ex.GetType().Name);}
var p=Plan(5);p.AlertDays=[1];p.SnoozeUntil=day.AddHours(15); Console.WriteLine($"Snooze today to 15:00 => next alert preview {AlertPlan.Upcoming(p,now,1).FirstOrDefault()?.At:dd MMM HH:mm}, at 15:00 dispatch={AlertDispatcher.Take([p],day.AddHours(15)).Count}");
```
