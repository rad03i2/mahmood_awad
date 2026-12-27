namespace StoreDebt;

public partial class Shell
{
    static PasswordBox PinBox(string name)
    {
        var box=new PasswordBox{
            MaxLength=4,PasswordChar='*',FontSize=26,MinHeight=52,Padding=new Thickness(12,6,12,6),
            HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
            FlowDirection=FlowDirection.LeftToRight,Foreground=Brush(Ink),Background=Brush(White),
            BorderBrush=Brush(Line),BorderThickness=new Thickness(1)
        };
        System.Windows.Automation.AutomationProperties.SetName(box,name);
        box.PreviewTextInput+=(_,e)=>e.Handled=!Digits(e.Text).All(char.IsAsciiDigit);
        DataObject.AddPastingHandler(box,(_,e)=>{
            if(e.DataObject.GetData(DataFormats.UnicodeText) is not string text||
                text.Length is <1 or >4||!Digits(text).All(char.IsAsciiDigit))e.CancelCommand();
        });
        return box;
    }
    void TotalDebtPinDialog(Action revealed)
    {
        bool setup=!vm.TotalPinConfigured;
        var pin=PinBox("رمز حماية إجمالي الديون");
        PasswordBox? confirmation=setup?PinBox("تأكيد رمز الحماية"):null;
        var error=P("",Red,14,true);error.Visibility=Visibility.Collapsed;
        void ClearFields(){pin.Clear();confirmation?.Clear();}
        void Cancel(){ClearFields();CloseModal();}
        void Fail(string message)
        {
            ClearFields();error.Text=message;error.Visibility=Visibility.Visible;
            UiSounds.Play(SoundEffect.Failure);pin.Focus();
        }
        void Submit()
        {
            var result=setup?vm.ConfigureTotalPin(pin.Password,confirmation!.Password):vm.UnlockTotal(pin.Password);
            ClearFields();
            if(result==TotalPinResult.Granted){CloseModal();revealed();return;}
            string message=result switch
            {
                TotalPinResult.InvalidFormat=>"أدخل أربعة أرقام فقط.",
                TotalPinResult.ConfirmationMismatch=>"الرمزان غير متطابقين. حاول مجددًا.",
                TotalPinResult.Incorrect=>"الرمز غير صحيح.",
                TotalPinResult.Locked=>"محاولات كثيرة. حاول بعد "+Num(vm.TotalPinRetrySeconds)+" ثانية.",
                TotalPinResult.AlreadyConfigured=>"الرمز موجود بالفعل. أغلق النافذة وأعد المحاولة.",
                TotalPinResult.NotConfigured=>"لم يُعثر على الرمز المحلي. أغلق النافذة وأعد المحاولة.",
                _=>"تعذّر الوصول إلى رمز الحماية. بقي المبلغ مخفيًا."
            };
            Fail(message);
        }
        pin.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;if(confirmation!=null)confirmation.Focus();else Submit();}};
        if(confirmation!=null)confirmation.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Submit();}};
        var confirmButton=Primary(setup?"حفظ وإظهار":"إظهار المبلغ",Submit);
        Modal(Col(15,T(setup?"تعيين رمز حماية إجمالي الديون":"إجمالي الديون",21,Ink,true,true),
            P(setup?"عيّن رمزًا من أربعة أرقام مرة واحدة على هذا الجهاز.":"أدخل رمز الحماية من أربعة أرقام لإظهار المبلغ.",Muted,15,true),
            Col(6,T("الرمز",14,Ink,true),pin),
            confirmation==null?null:Col(6,T("تأكيد الرمز",14,Ink,true),confirmation),
            error,Across("* 12 *",confirmButton,new Border(),Btn("إلغاء",Cancel))),410,pin,Cancel);
    }
}
