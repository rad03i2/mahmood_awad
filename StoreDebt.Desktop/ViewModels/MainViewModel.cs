namespace StoreDebt;

public enum Screen { Home, Customers, File, History, Settings, ManageCustomers }
public enum Secret { Total, TodayPaid, List, Person }
public sealed class MainViewModel(Ledger ledger)
{
    readonly HashSet<Secret> revealed=[];
    TotalDebtPin? totalPin;
    TotalDebtPin Pin=>totalPin??=new(ledger.Root);
    public bool TotalPinConfigured=>Pin.Configured;
    public int TotalPinRetrySeconds=>Pin.RetrySeconds;
    public Screen Page { get; private set; }
    public long Selected {get;private set;}
    public long? FilterId {get;private set;}
    public string Query {get;set;}="";
    public string Search {get;set;}="";
    public DateTime? Date {get;set;}
    public Customer? Person=>byId.GetValueOrDefault(Selected);
    public List<Customer> People {get;private set;}=[];
    Dictionary<long,Customer> byId=[];
    CustomerSearchIndex searchIndex=new([]);
    public long Collected {get;private set;}
    public long Debt {get;private set;}

    public void Select(long id)
    {
        if(id!=Selected)revealed.Remove(Secret.Person);
        Selected=id;
    }
    public void Go(Screen page,long? id=null)
    {
        Page=page;
        revealed.Clear();
        Search=Query="";
        Date=null;
        FilterId=null;
        if(id!=null)Select(id.Value);
        if(page==Screen.History && id!=null)
        {
            FilterId=id;
            Query=Person?.Name??"";
        }
    }
    public void ChangeQuery(string q){Query=q;FilterId=null;}
    public void Toggle(Secret key)
    {
        // Only hiding is allowed without authentication for the total.
        if(key==Secret.Total){revealed.Remove(key);return;}
        if(!revealed.Add(key))revealed.Remove(key);
    }
    public TotalPinResult ConfigureTotalPin(string pin,string confirmation)
    {
        revealed.Remove(Secret.Total);
        var result=Pin.Configure(pin,confirmation);
        if(result==TotalPinResult.Granted)revealed.Add(Secret.Total);
        return result;
    }
    public TotalPinResult UnlockTotal(string pin)
    {
        revealed.Remove(Secret.Total);
        var result=Pin.Verify(pin);
        if(result==TotalPinResult.Granted)revealed.Add(Secret.Total);
        return result;
    }
    public bool Visible(Secret key)=>revealed.Contains(key);
    public string Display(Secret key,long amount)=>Visible(key)?Money(amount):"••••••";
    public DashboardData ReadDashboard()
    {
        using var db=ledger.Open();
        var people=db.Customers.AsNoTracking().AsEnumerable()
            .OrderBy(x=>x.Name,StringComparer.Create(new CultureInfo("ar-IQ"),true)).ThenBy(x=>x.Id).ToList();
        var day=DateTime.Today;
        var end=day.AddDays(1);
        long collected=db.Transactions.Where(x=>x.Type==Kind.Payment && x.CreatedAt>=day && x.CreatedAt<end).Sum(x=>x.Amount);
        return new DashboardData(people,people.ToDictionary(p=>p.Id),
            new CustomerSearchIndex(people),people.Sum(p=>p.CurrentBalance),collected);
    }
    public void Apply(DashboardData data)
    {
        People=data.People;byId=data.ById;searchIndex=data.SearchIndex;Debt=data.Debt;Collected=data.Collected;
        if(Person==null)Select(People.FirstOrDefault()?.Id??0);
    }
    public void Refresh()=>Apply(ReadDashboard());
    public IReadOnlyList<Customer> Matches()=>searchIndex.Find(Search);
    public HistoryFilter CaptureHistory()
        =>searchIndex.ResolveHistory(new(Page==Screen.History,Page==Screen.History?FilterId:Selected,
            Page==Screen.History?Digits(Query.Trim()):"",Page==Screen.History?Date:null));
    public IQueryable<Entry> History(Books db)=>HistoryQuery.Filter(db,CaptureHistory());
    // Kept for callers that explicitly need the entire cycle. UI uses the bounded summary.
    public static List<Entry> Active(Books db,long id)=>HistoryQuery.ActiveRows(db,id)
        .OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id).ToList();
}
public sealed record DashboardData(List<Customer> People,Dictionary<long,Customer> ById,
    CustomerSearchIndex SearchIndex,long Debt,long Collected);
