namespace StoreDebt;
public partial class Shell
{
    FrameworkElement Paper(Customer p,CycleData cycle)
    {
        var entries=cycle.Rows;
        int shown=entries.Count;
        const string cols="77 151 * 105 104";
        var table=Col(0);
        table.Children.Add(Card(Across(cols,new[]{"النوع","التاريخ والوقت","التفاصيل","المبلغ","الدين بعدها"}
            .Select(x=>T(x,12,Muted,true)).ToArray()),9,Soft,7,false));
        foreach(var row in entries.Take(shown))
        {
            var color=row.Payment?Green:Red;
            var detail=P(string.IsNullOrWhiteSpace(row.Details)?row.Label:row.Details,Ink,13);
            detail.MaxHeight=42;detail.TextTrimming=TextTrimming.CharacterEllipsis;
            table.Children.Add(LineRow(Across(cols,T(row.Label,13,color,true),T(Stamp(row.CreatedAt),12),
                detail,T(row.Signed,13,color,true),T(Money(row.BalanceAfter),12)),9,9));
        }
        string label=shown==0?"لا يوجد دين قائم":shown==cycle.Total?"الحركات الفعّالة في تكوين الدين الحالي":
            $"آخر {shown} حركات من أصل {Num(cycle.Total)} حركة في الدورة الحالية";
        var sheet=Card(Col(16,Across("* a",Col(1,T("كشف حساب",25,Green,true),
            T("سجل العمليات المالية  ·  دفتر ديون المحل",13,Muted)),Pic("logo",152)),
            Card(Across("* *",Col(3,T("اسم الزبون",13,Muted),T(p.Name,16,Ink,true),T("تاريخ الكشف  ·  "+Today,13)),
                Col(3,T("رقم الهاتف",13,Muted),T(string.IsNullOrWhiteSpace(p.Phone)?"—":p.Phone,16,Ink,true),
                T("عدد الحركات المعروضة  ·  "+shown,13))),15),
            Card(Col(4,T("الدين الحالي",16,Red,true,true),T(Money(p.CurrentBalance),34,Red,true,true),
                P("فقط "+Words(p.CurrentBalance)+" لا غير",Red,15,true)),15,Blush,13,false),
            T(label,16,Ink,true),table,T("شكرًا لحسن تعاملكم",14,Green,true,true)),18,White,12,false);
        sheet.Width=618;sheet.FlowDirection=FlowDirection.RightToLeft;TextBlock.SetFontFamily(sheet,FontFamily);TextBlock.SetFontSize(sheet,15);
        NumberSubstitution.SetSubstitution(sheet,NumberSubstitutionMethod.European);
        return sheet;
    }
    internal static BitmapSource Render(FrameworkElement item,double scale=2)
    {
        if(!item.IsLoaded && !double.IsNaN(item.Width))
        {
            item=new Border{FlowDirection=FlowDirection.LeftToRight,Background=Brush(White),Width=item.Width,Child=item};
            item.Measure(new Size(item.Width,double.PositiveInfinity));
            item.Arrange(new Rect(item.DesiredSize));
        }
        item.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)Math.Ceiling(item.ActualWidth*scale),(int)Math.Ceiling(item.ActualHeight*scale),
            96*scale,96*scale,PixelFormats.Pbgra32);
        var drawing=new DrawingVisual();
        using(var ctx=drawing.RenderOpen())
            ctx.DrawRectangle(new VisualBrush(item){Stretch=Stretch.Fill},null,new Rect(0,0,item.ActualWidth,item.ActualHeight));
        bmp.Render(drawing);bmp.Freeze();return bmp;
    }
    void Statement(Customer p)=>TrackView(StatementAsync(p));
    async Task StatementAsync(Customer p)
    {
        using var source=new CancellationTokenSource();
        void Cancel(){source.Cancel();CloseModal();}
        Modal(Col(16,T("جارٍ إعداد كشف الحساب…",19,Ink,true),Btn("إلغاء",Cancel)),450,close:Cancel);
        var pending=overlay.Children[0];
        CycleData cycle;
        try{cycle=await ReadView(()=>{using var db=ledger.Open();return HistoryQuery.Cycle(db,p.Id);},source.Token);}
        catch(OperationCanceledException){return;}
        catch(Exception e){BackupWorker.Log(ledger.Root,"statement",e);if(overlay.Children.Contains(pending)){CloseModal();Notice("تعذّر إعداد كشف الحساب.",true);}return;}
        if(!overlay.Children.Contains(pending))return;
        var scroll=Scroll(Paper(p,cycle));
        var close=Btn("✕",CloseModal,Soft,Ink,true);close.Width=40;close.Height=40;
        var share=Primary("مشاركة كشف الحساب عبر واتساب",async ()=>{
            try
            {
                var number=PhoneNumber(p.Phone);
                var receipt=Render(Paper(p,cycle));
                bool attached=await WhatsApp.Prepare(number,Caption(p.CurrentBalance),receipt);
                if(!attached)Notice("الصورة جاهزة في الحافظة. راجع المحادثة والصقها باستخدام Ctrl + V.",true);
            }
            catch(ArgumentException e){Notice(e.Message,true);}
            catch{Notice("تحقق من تثبيت واتساب لسطح المكتب وإتاحة الحافظة ثم أعد المحاولة.",true);}
        });
        var body=Down("a 12 * 12 49",Across("a *",close,T("كشف حساب مالي",19,Ink,true)),new Border(),scroll,new Border(),share);
        body.Height=585;Modal(body,680);
    }
}
