using System.IO.Compression;
using System.Security.Cryptography;

namespace StoreDebt;

public record Manifest(DateTime CreatedUtc,string AppVersion,int SchemaVersion,long DataRevision,
    long DatabaseSize,string SHA256,string? Origin,string? Type);
public record Summary(int People,int Rows,long Debt,long Paid,long Revision)
{
    public long Net=>checked(Debt-Paid);
}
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
            && info.DatabaseSize==zip.GetEntry("database.db")!.Length && info.DatabaseSize is >0 and <= 1073741824);
        return info!;
    }
    public static Snapshot Read(string file,string root)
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
            c.Open();
            Check(c);
            if(m.SchemaVersion==Books.Schema)
            {
                Require((long?)Books.Execute(c,"PRAGMA user_version")==Books.Schema &&
                    (long?)Books.Execute(c,"SELECT DataRevision FROM Metadata WHERE Id=1")==m.DataRevision &&
                    (string?)Books.Execute(c,"SELECT Origin FROM Metadata WHERE Id=1")==m.Origin);
            }
            List<Customer> people=[];
            List<Entry> entries=[];
            using var cmd=c.CreateCommand();
            cmd.CommandText="SELECT * FROM Customers";
            using(var r=cmd.ExecuteReader())
            {
                while(r.Read())
                {
                    var person=new Customer{Id=Number(r,"Id"),Name=Digits(Text(r,"Name")),Phone=Digits(Text(r,"Phone")),
                        Address=Digits(Text(r,"Address")),Notes=Text(r,"Notes"),CreatedAt=r.GetDateTime(r.GetOrdinal("CreatedAt")),
                        CurrentBalance=Number(r,"CurrentBalance")};
                    Require(person.Id>0 && !string.IsNullOrWhiteSpace(person.Name));
                    people.Add(person);
                }
            }
            cmd.CommandText="SELECT * FROM Transactions ORDER BY CreatedAt,Id";
            using(var r=cmd.ExecuteReader())
            {
                while(r.Read()) entries.Add(new Entry{Id=Number(r,"Id"),CustomerId=Number(r,"CustomerId"),
                    Type=(Kind)checked((int)Number(r,"Type")),Amount=Number(r,"Amount"),
                    BalanceAfter=Number(r,"BalanceAfter"),Details=Digits(Text(r,"Details")),Notes=Digits(Text(r,"Notes")),
                    CreatedAt=r.GetDateTime(r.GetOrdinal("CreatedAt"))});
            }
            // Some early exports used 0/1. Accept only when the entire running ledger agrees.
            bool offset=m.SchemaVersion<Books.Schema && entries.Any(x=>(int)x.Type==0);
            var balances=people.ToDictionary(p=>p.Id,p=>0L);
            var seen=new HashSet<long>();
            foreach(var row in entries.OrderBy(e=>e.CreatedAt).ThenBy(e=>e.Id))
            {
                if(offset)row.Type++;
                Require(row.Id>0 && seen.Add(row.Id) && balances.ContainsKey(row.CustomerId));
                var next=row.Apply(balances[row.CustomerId]);
                Require(next==row.BalanceAfter);
                balances[row.CustomerId]=next;
            }
            Require(people.All(x=>balances[x.Id]==x.CurrentBalance));
            var snapshot=new Snapshot(m,people,entries);
            Require(snapshot.Stats.Net==people.Sum(x=>x.CurrentBalance));
            return snapshot;
        }
        finally
        {
            foreach(var ext in new[]{"","-shm","-wal"})File.Delete(path+ext);
        }

        long Number(SqliteDataReader r,string key)
        {
            var value=r[key];
            if(value is long l)return l;
            if(m.SchemaVersion<Books.Schema && value is string s &&
                long.TryParse(s,NumberStyles.None,English,out long n))return n;
            throw new InvalidDataException("النسخة تحتوي على قيمة عددية غير صالحة.");
        }
        static string? Text(SqliteDataReader r,string key)
        {
            for(int i=0;i<r.FieldCount;i++)
                if(r.GetName(i)==key)return r.IsDBNull(i)?null:r.GetString(i);
            return null;
        }
    }
}
