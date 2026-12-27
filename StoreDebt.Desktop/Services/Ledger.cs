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
        if (fresh)
        {
            using var db = new Books(FilePath,true);
            using var tx = db.Database.BeginTransaction();
            db.Database.ExecuteSqlRaw(db.Database.GenerateCreateScript());
            db.Metadata.Add(new());
            db.SaveChanges();
            db.Database.ExecuteSqlRaw("PRAGMA user_version=3;");
            tx.Commit();
        }
        // Existing ledgers need no EF model construction just to open and verify.
        using var c=Books.Connect(FilePath,SqliteOpenMode.ReadWrite);
        c.Open();
        Books.Execute(c,"PRAGMA synchronous=FULL; PRAGMA wal_autocheckpoint=1000;");
        if (Convert.ToInt32(Books.Execute(c,"PRAGMA user_version")) != Books.Schema)
            throw new InvalidDataException("إصدار قاعدة البيانات غير متوافق. لم تُحذف البيانات.");
        Books.Execute(c,"PRAGMA journal_mode=WAL;");
        Snapshot.Check(c); // Preserve the full startup integrity and foreign-key checks.
        using(var meta=c.CreateCommand())
        {
            meta.CommandText="SELECT Id,DataRevision,Origin,RestoredFromRevision,RestoredAtUtc,RestoreOperationId FROM Metadata";
            using var row=meta.ExecuteReader();
            if(!row.Read()||row.GetInt64(0)!=1||row.GetInt64(1)<0||string.IsNullOrWhiteSpace(row.GetString(2))||row.Read())
                throw new InvalidDataException("بيانات تعريف الدفتر غير متوافقة. لم تُحذف البيانات.");
        }
        // Additive, idempotent indexes preserve existing schema-3 files and backup compatibility.
        Books.Execute(c,"CREATE INDEX IF NOT EXISTS IX_Transactions_Type_CreatedAt ON Transactions(Type,CreatedAt);");
        Books.Execute(c,"CREATE INDEX IF NOT EXISTS IX_Transactions_CustomerId_CreatedAt_Id_BalanceAfter ON Transactions(CustomerId,CreatedAt,Id,BalanceAfter) WHERE BalanceAfter=0;");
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
                Recalculate(db,person,row.CreatedAt,row.Id);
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
        var originalDate=row.CreatedAt;var originalType=row.Type;var originalAmount=row.Amount;long id=row.Id;
        if(update is null)db.Transactions.Remove(row);else update(row);
        bool affectsBalance=update==null||row.CreatedAt!=originalDate||row.Type!=originalType||row.Amount!=originalAmount;
        var start=update!=null&&row.CreatedAt<originalDate?row.CreatedAt:originalDate;
        db.SaveChanges();
        if(affectsBalance)Recalculate(db,person,start,id);
    },update==null?"DeleteTransaction":"UpdateTransaction");

    // Only the changed chronological suffix is recomputed. SQLite streams the running
    // integer balance through a temporary table; all validation and writes are in the
    // existing transaction. No tracked collection proportional to the history length.
    static void Recalculate(Books db,Customer person,DateTime start,long id)
    {
        var earlier=db.Transactions.AsNoTracking().Where(x=>x.CustomerId==person.Id&&
            (x.CreatedAt<start||x.CreatedAt==start&&x.Id<id));
        long opening=earlier.OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id)
            .Select(x=>(long?)x.BalanceAfter).FirstOrDefault()??0;
        db.Database.ExecuteSqlRaw("CREATE TEMP TABLE RunningBalances(Id INTEGER PRIMARY KEY, Balance)");
        try
        {
            db.Database.ExecuteSqlInterpolated($"""
                INSERT INTO RunningBalances(Id,Balance)
                SELECT Id, CASE WHEN Type IN (1,2) AND typeof(Amount)='integer' AND Amount>0
                  THEN {opening} + SUM(CASE WHEN Type=1 THEN Amount ELSE -Amount END)
                    OVER (ORDER BY CreatedAt,Id ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW)
                  ELSE NULL END
                FROM Transactions WHERE CustomerId={person.Id} AND (CreatedAt,Id)>=({start},{id})
                """);
            long invalid=db.Database.SqlQueryRaw<long>("SELECT COUNT(*) AS Value FROM RunningBalances WHERE Balance IS NULL OR typeof(Balance)<>'integer' OR Balance<0").Single();
            if(invalid!=0)throw new InvalidOperationException("التسديد يتجاوز الدين في تاريخ الحركة أو يتعذر تمثيل المبلغ. راجع تسلسل الحركات.");
            db.Database.ExecuteSqlRaw("""
                UPDATE Transactions SET BalanceAfter=(SELECT Balance FROM RunningBalances WHERE Id=Transactions.Id)
                WHERE Id IN (SELECT Id FROM RunningBalances) AND BalanceAfter<>(SELECT Balance FROM RunningBalances WHERE Id=Transactions.Id)
                """);
            person.CurrentBalance=db.Transactions.AsNoTracking().Where(x=>x.CustomerId==person.Id)
                .OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id)
                .Select(x=>(long?)x.BalanceAfter).FirstOrDefault()??0;
        }
        finally{db.Database.ExecuteSqlRaw("DROP TABLE RunningBalances");}
    }
}
