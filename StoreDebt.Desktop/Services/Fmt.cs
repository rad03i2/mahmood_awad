namespace StoreDebt;

public static class Fmt
{
    public static readonly CultureInfo English=CultureInfo.InvariantCulture;
    public static string Version => typeof(Fmt).Assembly.GetName().Version!.ToString(3);
    public static string Digits(string? value)
    {
        if(string.IsNullOrEmpty(value))return "";
        for(int i=0;i<value.Length;i++)
        {
            char ch=value[i];
            if(ch is not (>= '\u0660' and <= '\u0669') and not (>= '\u06f0' and <= '\u06f9'))continue;
            return string.Create(value.Length,value,(target,source)=>{
                for(int n=0;n<source.Length;n++)
                {
                    char c=source[n];
                    target[n]=c is >= '\u0660' and <= '\u0669'?(char)(c-'\u0660'+'0'):
                        c is >= '\u06f0' and <= '\u06f9'?(char)(c-'\u06f0'+'0'):c;
                }
            });
        }
        return value;
    }
    public static string Num(long n)=>n.ToString("N0",English);
    public static string Money(long n)=>Num(n)+" د.ع";
    public static string Day(DateTime d)=>d.ToString("dd/MM/yyyy",English);
    public static string Clock(DateTime d)=>d.ToString("h:mm",English)+(d.Hour<12?" ص":" م");
    public static string Stamp(DateTime d)=>Day(d)+"  ·  "+Clock(d);
    public static string Today => new[]{"الأحد","الاثنين","الثلاثاء","الأربعاء","الخميس","الجمعة","السبت"}[(int)DateTime.Today.DayOfWeek]+"، "+Day(DateTime.Today);
    public static bool Parse(string text,out long value)
    {
        text=Digits(text.Trim());
        if(text.Length==0){value=0;return true;}
        if(long.TryParse(text.Replace(",",""),NumberStyles.None,English,out value)
            && (!text.Contains(',') || Num(value)==text)) return true;
        value=0;return false;
    }
    public static string PhoneNumber(string text)
    {
        string n=string.Concat(Digits(text).Where(char.IsAsciiDigit));
        if(n.StartsWith("00")) n=n[2..];
        if(n.StartsWith("07") && n.Length==11)n="964"+n[1..];
        if(n.StartsWith('7') && n.Length==10)n="964"+n;
        if(n.Length is < 10 or > 15 || n.StartsWith('0') || n.StartsWith("964") && n.Length!=13)
            throw new ArgumentException("أضف رقم هاتف صحيحًا للزبون قبل المشاركة.");
        return n;
    }
    public static string Caption(long amount) =>
        $"السلام عليكم\n\nكشف حساب الدين\n\nالدين الحالي: {Money(amount)}\n\nشكراً لحسن تعاملكم 🌹";

    static readonly string[] small=["","واحد","اثنان","ثلاثة","أربعة","خمسة","ستة","سبعة","ثمانية","تسعة","عشرة","أحد عشر","اثنا عشر","ثلاثة عشر","أربعة عشر","خمسة عشر","ستة عشر","سبعة عشر","ثمانية عشر","تسعة عشر"];
    static readonly string[] tens=["","","عشرون","ثلاثون","أربعون","خمسون","ستون","سبعون","ثمانون","تسعون"];
    static readonly string[] hundreds=["","مائة","مائتان","ثلاثمائة","أربعمائة","خمسمائة","ستمائة","سبعمائة","ثمانمائة","تسعمائة"];
    static readonly string[] unit=["","ألف","مليون","مليار","تريليون","كوادريليون","كوينتليون"];
    static readonly string[] plural=["","آلاف","ملايين","مليارات","تريليونات","كوادريليونات","كوينتليونات"];
    static string Join(params string[] parts)=>string.Join(" و",parts.Where(x=>x.Length>0));
    static string Group(int n)
    {
        int m=n%100;
        return Join(hundreds[n/100],m<20?small[m]:Join(small[m%10],tens[m/10]));
    }
    public static string Words(long amount)
    {
        if(amount==0) return "صفر دينار عراقي";
        if(amount<0) throw new ArgumentOutOfRangeException(nameof(amount));
        List<string> parts=[];
        for(int i=0; amount>0; i++,amount/=1000)
        {
            int n=(int)(amount%1000);
            if(n==0)continue;
            if(i==0)
                parts.Insert(0,n switch {1=>"دينار عراقي واحد",2=>"ديناران عراقيان",_=>Group(n)+(n%100 is >=3 and <=10?" دنانير عراقية":" دينار عراقي")});
            else
            {
                string s=(n%100) switch
                {
                    1=>Join(hundreds[n/100],unit[i]),
                    2=>Join(hundreds[n/100],unit[i]+"ان"),
                    >=3 and <=10=>Group(n)+" "+plural[i],
                    _=>(n==200?"مائتا":Group(n))+" "+unit[i]
                };
                parts.Insert(0,s+(parts.Count==0?" دينار عراقي":""));
            }
        }
        return Join(parts.ToArray());
    }
}
