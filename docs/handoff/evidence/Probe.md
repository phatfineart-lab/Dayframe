# Phase 6 · More options probe

Observed output from a temporary test library. Both issues reproduced. The probe records outcomes without asserting success. See the [isolated reproduction instructions](../03-Runbook.md).

```text
Isolated UI desktop ready. Test windows use the lower-right corner.
Invalid time '27:81' direct submit=False
invalid->More: editor time=00:00, amount='', notes=''
invalid->More: opened=True count delta=0 banner=
blocked write: editor time=10:30, amount='', notes=''
Editor accepted=True amount=123000 notes='Keep this note'
blocked write: opened=True count delta=0 banner=Could not save changes. Your draft was kept — please try again.
retry editor: editor time=10:30, amount='', notes=''
retry editor: opened=True count delta=0 banner=
Direct retry saved=True
Persisted amount='', notes='', time=10:30, count delta=1
```

## Extra.cs for a disposable copy of DayframeSmoke

```csharp
using Dayframe;
using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
internal static partial class VisualReview {
 static async Task Probe(MainWindow w,LibraryStore store,string folder) {
    w.SelectPage("Today");
    if(!store.Root.Contains("DayframeSmoke-"))throw new Exception("Not temporary");
    var q=w.OpenQuickAdd();
    ((RadioButton)q.FindName("ReminderMode")).IsChecked=true;
    ((TextBox)q.FindName("TitleBox")).Text="QA invoice";
    ((ComboBox)q.FindName("ReminderKindBox")).SelectedValue=ReminderKind.Subscription;
    var time=(ComboBox)q.FindName("ReminderTimeBox");
    var more=(Button)q.FindName("MoreOptionsButton");
    var count=store.Load().Reminders.Count;
    await Task.Delay(200);
    void Open(string test,bool save=false){
        bool opened=false;
        var op=q.Dispatcher.InvokeAsync(()=>{
          var ed=Application.Current.Windows.OfType<ReminderEditorWindow>().FirstOrDefault(x=>x.IsVisible);
          if(ed==null)return;
          opened=true;
          var amt=Field<TextBox>(ed,"_amount");var note=Field<TextBox>(ed,"_notes");
          Console.WriteLine($"{test}: editor time={Field<TextBox>(ed,"_time").Text}, amount='{amt.Text}', notes='{note.Text}'");
          if(save){
            amt.Text="123000";note.Text="Keep this note";
            typeof(ReminderEditorWindow).GetMethod("Save",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(ed,null);
            Console.WriteLine($"Editor accepted={ed.DialogResult} amount={ed.Result.Amount} notes='{ed.Result.Notes}'");
          }
          if(ed.IsVisible)ed.Close();
        },DispatcherPriority.ApplicationIdle);
        more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        op.Abort();
        Console.WriteLine($"{test}: opened={opened} count delta={store.Load().Reminders.Count-count} banner={((TextBlock)q.FindName("ErrorText")).Text}");
    }
    time.Text="27:81";
    Console.WriteLine($"Invalid time '{time.Text}' direct submit={q.Submit()}");
    Open("invalid->More");
    time.Text="10:30";
    await Task.Delay(100);
    var temp=Path.Combine(store.Root,"library.json.tmp");
    Directory.CreateDirectory(temp);
    try { Open("blocked write",true); } finally {Directory.Delete(temp);}
    Open("retry editor");
    Console.WriteLine($"Direct retry saved={q.Submit()}");
    var last=store.Load().Reminders.Last();
    Console.WriteLine($"Persisted amount='{last.Amount}', notes='{last.Notes}', time={last.DueAt:HH:mm}, count delta={store.Load().Reminders.Count-count}");
 }
}
```
