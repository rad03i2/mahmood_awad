using System.Runtime.InteropServices;
using System.Windows.Automation;
namespace StoreDebt;

public static class WhatsApp
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();

    static bool CorrectDraft(IntPtr hwnd,string caption)
    {
        try
        {
            GetWindowThreadProcessId(hwnd,out var id);
            using var proc=Process.GetProcessById((int)id);
            if(!proc.ProcessName.Equals("WhatsApp",StringComparison.OrdinalIgnoreCase))return false;
            var editor=AutomationElement.FocusedElement;
            if(editor==null||editor.Current.ProcessId!=id)return false;
            string text=editor.TryGetCurrentPattern(ValuePattern.Pattern,out var v)?((ValuePattern)v).Current.Value:
                editor.TryGetCurrentPattern(TextPattern.Pattern,out var t)?((TextPattern)t).DocumentRange.GetText(512):"";
            return text.Replace("\r","").Trim()==caption;
        }
        catch{return false;}
    }
    public static async Task<bool> Prepare(string number,string caption,BitmapSource receipt)
    {
        using var png=new MemoryStream();
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(receipt));encoder.Save(png);
        png.Position=0;
        var data=new DataObject();data.SetImage(receipt);data.SetData("PNG",png);
        Clipboard.SetDataObject(data,true);
        uint sequence=GetClipboardSequenceNumber();
        Process.Start(new ProcessStartInfo("whatsapp://send?phone="+number+"&text="+Uri.EscapeDataString(caption)){UseShellExecute=true});
        // Paste only when the focused WhatsApp editor exposes the exact prepared draft.
        // Never send, press Enter, or type into an unverified window.
        for(int i=0;i<12;i++)
        {
            await Task.Delay(400);
            var window=GetForegroundWindow();
            if(!await Task.Run(()=>CorrectDraft(window,caption)))continue;
            if(window!=GetForegroundWindow()||GetClipboardSequenceNumber()!=sequence || Keyboard.Modifiers!=ModifierKeys.None)return false;
            keybd_event(17,0,0,0); keybd_event(86,0,0,0);keybd_event(86,0,2,0);keybd_event(17,0,2,0);
            return true;
        }
        return false;
    }
}
