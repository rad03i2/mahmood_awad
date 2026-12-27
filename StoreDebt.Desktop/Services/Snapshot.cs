using System.IO.Compression;
using System.Security.Cryptography;

namespace StoreDebt;

public record Manifest(DateTime CreatedUtc,string AppVersion,int SchemaVersion,long DataRevision,
    long DatabaseSize,string SHA256,string? Origin,string? Type);
public record Summary(int People,int Rows,long Debt,long Paid,long Revision)
{
    public long Net=>checked(Debt-Paid);
}
public sealed record VerifiedSnapshot(Manifest Info,Summary Stats);
public sealed record Snapshot(Manifest Info,List<Customer> People,List<Entry> Rows)
{
    public Summary Stats => new(People.Count,Rows.Count,Rows.Where(x=>!x.Payment).Sum(x=>x.Amount),
        Rows.Where(x=>x.Payment).Sum(x=>x.Amount),Info.DataRevision);
    public static string Hash(string path)
    {
        using var input=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input));
    }
    static void Require(bool ok)
    {
        if(!ok)throw new InvalidDataException("النسخة تالفة أو غير متوافقة. لم تتغير بياناتك.");
    }
    public static void Check(SqliteConnection c)
    {
        Books.Execute(c,"PRAGMA trusted_schema=OFF;");
        Require((string?)Books.Execute(c,"PRAGMA quick_check")=="ok" &&
            Books.Execute(c,"PRAGMA foreign_key_check")==null);
    }
    public static Manifest Header(ZipArchive zip)
    {
        var m=zip.GetEntry("manifest.json");
        Require(zip.Entries.Count==2 && m!=null && m.Length<=65536 && zip.GetEntry("database.db")!=null);
        using var stream=m!.Open();
        var info=JsonSerializer.Deserialize<Manifest>(stream,new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
        Require(info!=null && info.SchemaVersion is >=1 and <=Books.Schema && info.DataRevision>=0
            && info.DatabaseSize==zip.GetEntry("database.db")!.Length && info.DatabaseSize is >0 and <= 8L*1024*1024*1024);
        return info!;
    }
    public static Snapshot Read(string file,string root)
    {
        List<Customer> people=[];List<Entry> rows=[];
        var verified=Visit(file,root,people.Add,rows.Add);
        return new Snapshot(verified.Info,people,rows);
    }
    // The normal backup path validates and totals every row without retaining the
    // transaction objects. The import path can consume validated rows incrementally.
    public static VerifiedSnapshot Visit(string file,string root,Action<Customer>? onPerson=null,Action<Entry>? onEntry=null)
    {
        using var zip=ZipFile.OpenRead(file);
        var m=Header(zip);
        string path=Path.Combine(root,Guid.NewGuid()+".tmp");
        try
        {
            using(var from=zip.GetEntry("database.db")!.Open())
            using(var to=File.Create(path))
            {
                byte[] bytes=new byte[81920];
                int got;
                while((got=from.Read(bytes))>0)
                {
                    Require(to.Length+got<=m.DatabaseSize);
                    to.Write(bytes,0,got);
                }
                Require(to.Length==m.DatabaseSize);
            }
            Require(string.Equals(m.SHA256,Hash(path),StringComparison.OrdinalIgnoreCase));
            using var c=Books.Connect(path,SqliteOpenMode.ReadOnly);
            c.Open();Check(c);
            if(m.SchemaVersion==Books.Schema)
            {
                Require((long?)Books.Execute(c,"PRAGMA user_version")==Books.Schema &&
                    (long?)Books.Execute(c,"SELECT DataRevision FROM Metadata WHERE Id=1")==m.DataRevision &&
                    (string?)Books.Execute(c,"SELECT Origin FROM Metadata WHERE Id=1")==m.Origin);
            }
            Dictionary<long,long> expected=[];
            Dictionary<long,long> balances=[];
            long expectedNet=0;
            using var cmd=c.CreateCommand();
            cmd.CommandText="SELECT * FROM Customers";
            using(var r=cmd.ExecuteReader())
            {
                var columns=Columns(r);
                while(r.Read())
                {
                    var person=new Customer{Id=Number(r,columns,"Id"),Name=Digits(Text(r,columns,"Name")),Phone=Digits(Text(r,columns,"Phone")),
                        Address=Digits(Text(r,columns,"Address")),Notes=Text(r,columns,"Notes"),CreatedAt=r.GetDateTime(columns["CreatedAt"]),
                        CurrentBalance=Number(r,columns,"CurrentBalance")};
                    Require(person.Id>0&&!string.IsNullOrWhiteSpace(person.Name)&&person.CurrentBalance>=0&&expected.TryAdd(person.Id,person.CurrentBalance));
                    balances.Add(person.Id,0);
                    expectedNet=checked(expectedNet+person.CurrentBalance);
                    onPerson?.Invoke(person);
                }
            }
            // Legacy exports used either 0/1 or 1/2. Determine offset only for legacy
            // files, then validate every running balance using that single convention.
            bool offset=m.SchemaVersion<Books.Schema&&
                (long)Books.Execute(c,"SELECT EXISTS(SELECT 1 FROM Transactions WHERE CAST(Type AS INTEGER)=0)")!!=0;
            cmd.CommandText="SELECT * FROM Transactions ORDER BY CreatedAt,Id";
            var seen=new HashSet<long>();
            int count=0;long debt=0,paid=0;
            using(var r=cmd.ExecuteReader())
            {
                var columns=Columns(r);
                while(r.Read())
                {
                    var row=new Entry{Id=Number(r,columns,"Id"),CustomerId=Number(r,columns,"CustomerId"),
                        Type=(Kind)checked((int)Number(r,columns,"Type")),Amount=Number(r,columns,"Amount"),
                        BalanceAfter=Number(r,columns,"BalanceAfter"),Details=Digits(Text(r,columns,"Details")),Notes=Digits(Text(r,columns,"Notes")),
                        CreatedAt=r.GetDateTime(columns["CreatedAt"])};
                    if(offset)row.Type++;
                    Require(row.Id>0&&seen.Add(row.Id)&&balances.ContainsKey(row.CustomerId));
                    var next=row.Apply(balances[row.CustomerId]);
                    Require(next==row.BalanceAfter);
                    balances[row.CustomerId]=next;
                    if(row.Payment)paid=checked(paid+row.Amount);else debt=checked(debt+row.Amount);
                    count=checked(count+1);
                    onEntry?.Invoke(row);
                }
            }
            Require(expected.All(p=>balances[p.Key]==p.Value));
            var summary=new Summary(expected.Count,count,debt,paid,m.DataRevision);
            Require(summary.Net==expectedNet);
            return new VerifiedSnapshot(m,summary);
        }
        finally
        {
            foreach(var ext in new[]{"","-shm","-wal"})File.Delete(path+ext);
        }

        static Dictionary<string,int> Columns(SqliteDataReader r)=>Enumerable.Range(0,r.FieldCount).ToDictionary(r.GetName,i=>i);
        long Number(SqliteDataReader r,Dictionary<string,int> columns,string key)
        {
            var value=r.GetValue(columns[key]);
            if(value is long l)return l;
            if(m.SchemaVersion<Books.Schema&&value is string s&&long.TryParse(s,NumberStyles.None,English,out long n))return n;
            throw new InvalidDataException("النسخة تحتوي على قيمة عددية غير صالحة.");
        }
        static string? Text(SqliteDataReader r,Dictionary<string,int> columns,string key)
            =>columns.TryGetValue(key,out int i)&&!r.IsDBNull(i)?r.GetString(i):null;
    }
}
