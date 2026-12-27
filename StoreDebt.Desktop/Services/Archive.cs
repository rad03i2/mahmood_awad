using System.IO.Compression;
using Microsoft.EntityFrameworkCore.Storage;

namespace StoreDebt;

public sealed class Archive(Ledger ledger)
{
    readonly object archiveGate=new();
    readonly object verifiedGate=new();
    readonly Dictionary<string,VerifiedSnapshot> verified=[];
    public const string Name="StoreDebt_Latest.sdbak";
    public string Folder=>Path.Combine(ledger.Root,"Backups");
    public string Latest=>Path.Combine(Folder,"Latest",Name);
    public string Daily=>Path.Combine(Folder,"Daily",$"StoreDebt_Daily_{DateTime.Today:yyyy-MM-dd}.sdbak");
    public string Monthly=>Path.Combine(Folder,"Monthly",$"StoreDebt_Monthly_{DateTime.Today:yyyy-MM}.sdbak");
    public IEnumerable<string> List(string layer)
    {
        string dir=Path.Combine(Folder,layer);
        return Directory.Exists(dir)? Directory.GetFiles(dir,"*.sdbak").OrderByDescending(File.GetLastWriteTimeUtc):[];
    }
    public Snapshot Inspect(string path)=>Snapshot.Read(path,ledger.Root);
    public VerifiedSnapshot Preview(string path)=>Snapshot.Visit(path,ledger.Root);
    // Cache only by cryptographic hash of the actual archive bytes, never file name or timestamp.
    public VerifiedSnapshot Validated(string path)
    {
        string hash=Snapshot.Hash(path);
        lock(verifiedGate)if(verified.TryGetValue(hash,out var previous))return previous;
        var result=Preview(path);
        if(Snapshot.Hash(path)!=hash)throw new IOException("تغيّرت النسخة أثناء التحقق.");
        lock(verifiedGate){if(verified.Count>=32)verified.Clear();verified[hash]=result;}
        return result;
    }

    public static void Atomic(string file,Action<string> create)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var pending=file+"."+Guid.NewGuid()+".tmp";
        try
        {
            create(pending);
            using(var f=new FileStream(pending,FileMode.Open,FileAccess.Write)) f.Flush(true);
            if(File.Exists(file))File.Replace(pending,file,null);
            else File.Move(pending,file);
        }
        finally{File.Delete(pending);}
    }
    public static void Copy(string file,string target,string? expectedHash=null) => Atomic(target,tmp=>{
        File.Copy(file,tmp);
        if((expectedHash??Snapshot.Hash(file))!=Snapshot.Hash(tmp))throw new IOException("تعذّر التحقق من النسخة.");
    });

    void Build(string target,string purpose)
    {
        Atomic(target,temp=>{
            string path=Path.Combine(ledger.Root,Guid.NewGuid()+".tmp");
            try
            {
                using var db=ledger.Open();
                long revision;
                string origin;
                using(var copy=Books.Connect(path,SqliteOpenMode.ReadWriteCreate))
                {
                    copy.Open();
                    ((SqliteConnection)db.Database.GetDbConnection()).BackupDatabase(copy);
                    Books.Execute(copy,"PRAGMA journal_mode=DELETE;");
                    revision=(long)Books.Execute(copy,"SELECT DataRevision FROM Metadata WHERE Id=1")!;
                    origin=(string)Books.Execute(copy,"SELECT Origin FROM Metadata WHERE Id=1")!;
                }
                var info=new Manifest(DateTime.UtcNow,Fmt.Version,Books.Schema,revision,
                    new FileInfo(path).Length,Snapshot.Hash(path),origin,purpose);
                using(var zip=ZipFile.Open(temp,ZipArchiveMode.Create))
                {
                    zip.CreateEntryFromFile(path,"database.db",CompressionLevel.Fastest);
                    using var json=zip.CreateEntry("manifest.json").Open();
                    JsonSerializer.Serialize(json,info);
                }
                Validated(temp);
            }
            finally{ File.Delete(path); }
        });
    }
    void Trim(string layer,int count)
    {
        foreach(var old in List(layer).Skip(count))File.Delete(old);
    }
    internal void Safety(string reason)
    {
        string name=$"Safety_{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fffffff}_{reason}.sdbak";
        Build(Path.Combine(Folder,"Safety",name),reason);
        Trim("Safety",20);
    }

    public bool Sync()
    {
        lock(archiveGate)
        {
            using var db=ledger.Open();
            var state=db.Metadata.Single();
            Manifest? prev=null;
            if(File.Exists(Latest))
            {
                try{prev=Validated(Latest).Info;}
                catch(InvalidDataException){ /* regenerate from the verified live ledger */ }
            }
            if(prev!=null && (prev.Origin!=state.Origin || prev.DataRevision>state.DataRevision))
                throw new InvalidOperationException("توجد نسخة أحدث أو من دفتر آخر. راجع الاستعادة أولًا.");
            bool changed=prev?.DataRevision!=state.DataRevision;
            if(changed)Build(Latest,"Latest");
            string latestHash=Snapshot.Hash(Latest);
            foreach(var file in new[]{Daily,Monthly})
            {
                if(!File.Exists(file) || Snapshot.Hash(file)!=latestHash)
                {
                    Copy(Latest,file,latestHash);
                    changed=true;
                }
            }
            Trim("Daily",30); Trim("Monthly",24);
            return changed;
        }
    }

    // Serialize mirror comparison and copying with replacement of Latest so the
    // revision checked is the revision copied. This never holds the ledger write gate.
    internal string MirrorTo(string target,string? restoredHash)
    {
        lock(archiveGate)
        {
            var here=Validated(Latest).Info;
            string hash=Snapshot.Hash(Latest);
            if(File.Exists(target))
            {
                if(Snapshot.Hash(target)==hash)return "محدّثة";
                var there=Validated(target).Info;
                if((there.Origin!=here.Origin&&there.SHA256!=restoredHash)||there.DataRevision>=here.DataRevision)
                    return "توجد نسخة مختلفة. عاينها قبل اختيار مجلد جديد.";
            }
            Copy(Latest,target,hash);
            return "محدّثة";
        }
    }

    // Import only validated rows into our own schema. All live writes, including metadata,
    // share a single WAL transaction. No executable, schema or settings are imported.
    public void Restore(string path,string expectedHash,long expectedLiveRevision)
    {
        lock(archiveGate)RestoreLocked(path,expectedHash,expectedLiveRevision);
    }
    void RestoreLocked(string path,string expectedHash,long expectedLiveRevision)
    {
        var snapshot=Preview(path);
        if(!string.Equals(snapshot.Info.SHA256,expectedHash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("تغيّرت النسخة. أعد المعاينة.");
        long floor=snapshot.Info.DataRevision;
        if(File.Exists(Latest))
        {
            try{floor=Math.Max(floor,Validated(Latest).Info.DataRevision);}
            catch(InvalidDataException){ }
        }
        ledger.Write(db=>{
            var state=db.Metadata.Single();
            if(state.DataRevision!=expectedLiveRevision)throw new InvalidOperationException("تغيّر الدفتر. أعد المعاينة.");
            db.Transactions.ExecuteDelete();
            db.Customers.ExecuteDelete();
            var connection=(SqliteConnection)db.Database.GetDbConnection();
            var tx=(SqliteTransaction)db.Database.CurrentTransaction!.GetDbTransaction();
            using var person=connection.CreateCommand();
            person.Transaction=tx;
            person.CommandText="INSERT INTO Customers(Id,Name,Phone,Address,Notes,CreatedAt,CurrentBalance) VALUES($id,$name,$phone,$address,$notes,$date,$balance)";
            foreach(var name in new[]{"$id","$name","$phone","$address","$notes","$date","$balance"})person.Parameters.AddWithValue(name,DBNull.Value);
            person.Prepare();
            using var entry=connection.CreateCommand();
            entry.Transaction=tx;
            entry.CommandText="INSERT INTO Transactions(Id,CustomerId,Type,Amount,BalanceAfter,Details,Notes,CreatedAt) VALUES($id,$customer,$type,$amount,$balance,$details,$notes,$date)";
            foreach(var name in new[]{"$id","$customer","$type","$amount","$balance","$details","$notes","$date"})entry.Parameters.AddWithValue(name,DBNull.Value);
            entry.Prepare();
            // Validate again while streaming into our own tables. A failed row, changed
            // archive, or mismatched final total rolls back every imported row.
            var imported=Snapshot.Visit(path,ledger.Root,p=>{
                person.Parameters[0].Value=p.Id;person.Parameters[1].Value=p.Name;person.Parameters[2].Value=p.Phone;
                person.Parameters[3].Value=(object?)p.Address??DBNull.Value;person.Parameters[4].Value=(object?)p.Notes??DBNull.Value;
                person.Parameters[5].Value=p.CreatedAt;person.Parameters[6].Value=p.CurrentBalance;
                person.ExecuteNonQuery();
            },e=>{
                entry.Parameters[0].Value=e.Id;entry.Parameters[1].Value=e.CustomerId;entry.Parameters[2].Value=(int)e.Type;
                entry.Parameters[3].Value=e.Amount;entry.Parameters[4].Value=e.BalanceAfter;entry.Parameters[5].Value=(object?)e.Details??DBNull.Value;
                entry.Parameters[6].Value=(object?)e.Notes??DBNull.Value;entry.Parameters[7].Value=e.CreatedAt;
                entry.ExecuteNonQuery();
            });
            if(imported.Info!=snapshot.Info||imported.Stats!=snapshot.Stats||
               db.Customers.Count()!=snapshot.Stats.People||db.Transactions.Count()!=snapshot.Stats.Rows||
               db.Customers.Sum(x=>x.CurrentBalance)!=snapshot.Stats.Net)
                throw new InvalidDataException("لم تتطابق البيانات بعد الاستعادة.");
            state.RestoredFromRevision=snapshot.Info.DataRevision;
            state.RestoredAtUtc=DateTime.UtcNow;
            state.RestoreOperationId=Guid.NewGuid().ToString("N");
        },"BeforeRestore",floor);
    }
}
