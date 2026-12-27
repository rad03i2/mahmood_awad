namespace StoreDebt;

public sealed class Customer
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Address { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public long CurrentBalance { get; set; }
}

public enum Kind { Debt = 1, Payment = 2 }

public sealed class Entry
{
    public long Id { get; set; }
    public long CustomerId { get; set; }
    public Kind Type { get; set; }
    public long Amount { get; set; }
    public long BalanceAfter { get; set; }
    public string? Details { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public Customer Customer { get; set; } = null!;
    public bool Payment => Type == Kind.Payment;
    public string Label => Payment ? "تسديد" : "دين جديد";
    public string Signed => (Payment ? "−" : "+") + Money(Amount);
    public long Apply(long balance)
    {
        if (Type is not (Kind.Debt or Kind.Payment) || Amount <= 0)
            throw new InvalidDataException("تحقق من نوع الحركة والمبلغ.");
        long next = checked(balance + (Payment ? -Amount : Amount));
        if (next < 0) throw new InvalidOperationException("التسديد يتجاوز الدين في تاريخ الحركة. راجع تسلسل الحركات.");
        return next;
    }
}

public sealed class BookState
{
    public int Id { get; set; } = 1;
    public long DataRevision { get; set; }
    public string Origin { get; set; } = Guid.NewGuid().ToString("N");
    public long? RestoredFromRevision { get; set; }
    public DateTime? RestoredAtUtc { get; set; }
    public string? RestoreOperationId { get; set; }
}

public sealed class Books : DbContext
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Entry> Transactions => Set<Entry>();
    public DbSet<BookState> Metadata => Set<BookState>();
    public const int Schema = 3;
    public Books(string path, bool create = false)
    {
        var connection = Connect(path, create ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite);
        Database.SetDbConnection(connection, contextOwnsConnection:true);
        Database.OpenConnection();
        Execute(connection,"PRAGMA synchronous=FULL; PRAGMA wal_autocheckpoint=1000;");
    }
    protected override void OnConfiguring(DbContextOptionsBuilder b) => b.UseSqlite();
    public static SqliteConnection Connect(string file, SqliteOpenMode mode) =>
        new(new SqliteConnectionStringBuilder {
            DataSource = file, Mode = mode, Pooling = false, ForeignKeys = true, DefaultTimeout = 5
        }.ToString());

    public static object? Execute(SqliteConnection c,string sql)
    {
        using var cmd=c.CreateCommand();
        cmd.CommandText=sql;
        return cmd.ExecuteScalar();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Customer>().HasIndex(x=>x.Name);
        model.Entity<Customer>().HasIndex(x=>x.Phone);
        model.Entity<Entry>().HasOne(x=>x.Customer).WithMany().HasForeignKey(x=>x.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);
        model.Entity<Entry>().HasIndex(x=>new {x.CustomerId,x.CreatedAt,x.Id});
        model.Entity<Entry>().HasIndex(x=>x.CreatedAt);
        model.Entity<Entry>().HasIndex(x=>new {x.Type,x.CreatedAt});
        model.Entity<Entry>().HasIndex(x=>new {x.CustomerId,x.CreatedAt,x.Id,x.BalanceAfter})
            .HasFilter("BalanceAfter = 0");
        model.Entity<BookState>().Property(x=>x.Id).ValueGeneratedNever();
    }
}
