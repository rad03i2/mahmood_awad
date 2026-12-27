namespace StoreDebt;

public sealed class Ledger
{
    public string Root { get; }
    public string FilePath => Path.Combine(Root, "storedebt.db");
    internal readonly object Gate = new();
    public Archive Archive { get; }
    public Books Open() => new(FilePath);
    public event Action? Committed;
    public Ledger(string root)
    {
        Root = root;
        Directory.CreateDirectory(root);
        Archive = new(this);
        bool fresh = !File.Exists(FilePath);
        if (fresh && File.Exists(Archive.Latest))
            throw new IOException("قاعدة البيانات غير موجودة. توجد نسخة محفوظة، لن تُستبدل بقاعدة فارغة.");
        using var db = new Books(FilePath,fresh);
        if (fresh)
        {
            using var tx = db.Database.BeginTransaction();
            db.Database.ExecuteSqlRaw(db.Database.GenerateCreateScript());
            db.Metadata.Add(new());
            db.SaveChanges();
            db.Database.ExecuteSqlRaw("PRAGMA user_version=3;");
            tx.Commit();
        }
        var c = (SqliteConnection)db.Database.GetDbConnection();
        if (Convert.ToInt32(Books.Execute(c,"PRAGMA user_version")) != Books.Schema)
            throw new InvalidDataException("إصدار قاعدة البيانات غير متوافق. لم تُحذف البيانات.");
        Books.Execute(c,"PRAGMA journal_mode=WAL;");
        Snapshot.Check(c);
        _ = db.Metadata.Single();
    }

    internal void Write(Action<Books> apply, string? safety=null, long revisionFloor=0)
    {
        lock(Gate)
        {
            using var db=Open();
            if(safety!=null) Archive.Safety(safety);
            using var tx=db.Database.BeginTransaction();
            var state=db.Metadata.Single();
            apply(db);
            state.DataRevision=checked(Math.Max(state.DataRevision,revisionFloor)+1);
            db.SaveChanges();
            tx.Commit();
        }
        Committed?.Invoke();
    }

    public long SaveCustomer(long id, string name, string phone="",string address="",long previous=0)
    {
        name=Digits(name.Trim());
        if(name.Length==0 || previous<0 || (id!=0 && previous!=0))
            throw new ArgumentException("تحقق من الاسم والمبلغ السابق.");
        Write(db=>{
            var person=id==0 ? new Customer() : db.Customers.Single(x=>x.Id==id);
            person.Name=name;
            person.Address=Digits(address.Trim());
            person.Phone=Digits(phone.Trim());
            if (id!=0) return;
            db.Customers.Add(person);
            if(previous>0)
            {
                person.CurrentBalance=previous;
                db.Transactions.Add(new Entry{ Customer=person,Type=Kind.Debt,Amount=previous,
                    BalanceAfter=previous,Details="دين سابق",CreatedAt=person.CreatedAt });
            }
            db.SaveChanges();
            id=person.Id;
        });
        return id;
    }

    public void DeleteCustomer(long id) => Write(db=>{
        var person=db.Customers.Single(x=>x.Id==id);
        if(person.CurrentBalance!=0) throw new InvalidOperationException(DebtBlock);
        db.Customers.Remove(person);
    },"DeleteCustomer");

    public const string DebtBlock="لا يمكن حذف الزبون لوجود دين حالي في حسابه. يجب تسديد الدين أولًا.";

    public long Post(long id,Kind type,long amount,string details="",string notes="",DateTime? when=null)
    {
        long after=0;
        Write(db=>{
            var person=db.Customers.Single(x=>x.Id==id);
            var row=new Entry{Customer=person,Type=type,Amount=amount,Details=Digits(details),
                Notes=Digits(notes),CreatedAt=when??DateTime.Now};
            var last=db.Transactions.Where(x=>x.CustomerId==id).Max(x=>(DateTime?)x.CreatedAt);
            row.BalanceAfter=row.Apply(person.CurrentBalance);
            db.Transactions.Add(row);
            person.CurrentBalance=row.BalanceAfter;
            if(last>row.CreatedAt)
            {
                db.SaveChanges();
                Recalculate(db,person);
            }
            after=person.CurrentBalance;
        });
        return after;
    }

    public void Edit(long entryId,Kind type,long amount,DateTime date,string details,string notes) =>
        Change(entryId,row=>{
            row.Type=type; row.Amount=amount; row.CreatedAt=date;
            row.Details=Digits(details); row.Notes=Digits(notes);
        });

    public void Remove(long entryId) => Change(entryId,null);

    void Change(long entryId,Action<Entry>? update) => Write(db=>{
        var row=db.Transactions.Include(x=>x.Customer).Single(x=>x.Id==entryId);
        var person=row.Customer;
        if(update is null) db.Transactions.Remove(row); else update(row);
        db.SaveChanges();
        Recalculate(db,person);
    },update==null?"DeleteTransaction":"UpdateTransaction");

    static void Recalculate(Books db,Customer person)
    {
        long balance=0;
        foreach(var row in db.Transactions.Where(x=>x.CustomerId==person.Id).OrderBy(x=>x.CreatedAt).ThenBy(x=>x.Id))
            row.BalanceAfter=balance=row.Apply(balance);
        person.CurrentBalance=balance;
    }
}
