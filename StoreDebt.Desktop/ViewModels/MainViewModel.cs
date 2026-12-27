namespace StoreDebt;

public enum Screen { Home, Customers, File, History, Settings }
public enum Secret { Total, TodayPaid, List, Person }
public sealed class MainViewModel(Ledger ledger)
{
    readonly HashSet<Secret> revealed=[];
    public Screen Page { get; private set; }
    public long Selected {get;private set;}
    public long? FilterId {get;private set;}
    public string Query {get;set;}="";
    public string Search {get;set;}="";
    public DateTime? Date {get;set;}
    public Customer? Person=>People.FirstOrDefault(x=>x.Id==Selected);
    public List<Customer> People {get;private set;}=[];
    public long Collected {get;private set;}
    public long Debt=>People.Sum(p=>p.CurrentBalance);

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
    public void Toggle(Secret key){if(!revealed.Add(key))revealed.Remove(key);}
    public bool Visible(Secret key)=>revealed.Contains(key);
    public string Display(Secret key,long amount)=>Visible(key)?Money(amount):"••••••";
    public void Refresh()
    {
        using var db=ledger.Open();
        People=db.Customers.AsNoTracking().AsEnumerable()
            .OrderBy(x=>x.Name,StringComparer.Create(new CultureInfo("ar-IQ"),true)).ThenBy(x=>x.Id).ToList();
        var day=DateTime.Today;
        var end=day.AddDays(1);
        Collected=db.Transactions.Where(x=>x.Type==Kind.Payment && x.CreatedAt>=day && x.CreatedAt<end).Sum(x=>x.Amount);
        if(Person==null)Select(People.FirstOrDefault()?.Id??0);
    }
    public IEnumerable<Customer> Matches()
    {
        var term=Digits(Search.Trim());
        return People.Where(p=>string.Join(" ",p.Name,p.Phone,p.Address).Contains(term,StringComparison.CurrentCultureIgnoreCase));
    }
    public IQueryable<Entry> History(Books db)
    {
        var q=db.Transactions.Include(x=>x.Customer).AsNoTracking();
        if(Page!=Screen.History)return q.Where(x=>x.CustomerId==Selected);
        if(FilterId is long id)q=q.Where(x=>x.CustomerId==id);
        else if(Digits(Query.Trim()) is { Length:>0 } s)
            q=q.Where(x=>x.Customer.Name.Contains(s)||x.Customer.Phone.Contains(s)||
                 (x.Details!=null && x.Details.Contains(s))||(x.Notes!=null && x.Notes.Contains(s)));
        if(Date is DateTime d)
        {
            var end=d.AddDays(1);
            q=q.Where(x=>x.CreatedAt>=d && x.CreatedAt<end);
        }
        return q;
    }
    public static List<Entry> Active(Books db,long id) => db.Transactions.AsNoTracking()
        .Where(t=>t.CustomerId==id).OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id)
        .AsEnumerable().TakeWhile(x=>x.BalanceAfter!=0).ToList();
}
