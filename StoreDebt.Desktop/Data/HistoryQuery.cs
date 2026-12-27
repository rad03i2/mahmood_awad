namespace StoreDebt;

public sealed record HistoryFilter(bool All,long? CustomerId,string Term,DateTime? Day);
public sealed record HistoryCursor(DateTime At,long Id);
public sealed record HistoryPageData(List<Entry> Rows,HistoryCursor? Next,int? Total);
public sealed record CycleData(List<Entry> Rows,int Total);
public sealed record CustomerTotals(long Debts,long Payments,int Count);

public static class HistoryQuery
{
    public const int PageSize=25;
    // A tuple comparison uses the ordered SQLite index even for pages far from the first.
    public static IQueryable<Entry> Filter(Books db,HistoryFilter filter,HistoryCursor? cursor=null)
    {
        IQueryable<Entry> q=cursor==null?db.Transactions:db.Transactions.FromSqlInterpolated(
            $"SELECT * FROM Transactions WHERE (CreatedAt,Id) < ({cursor.At},{cursor.Id})");
        q=q.AsNoTracking().Include(x=>x.Customer);
        if(filter.CustomerId is long id)q=q.Where(x=>x.CustomerId==id);
        else if(filter.All&&filter.Term.Length>0)
        {
            string s=filter.Term;
            q=q.Where(x=>x.Customer.Name.Contains(s)||x.Customer.Phone.Contains(s)||
                 (x.Details!=null&&x.Details.Contains(s))||(x.Notes!=null&&x.Notes.Contains(s)));
        }
        if(filter.Day is DateTime d)
        {
            var end=d.AddDays(1);
            q=q.Where(x=>x.CreatedAt>=d&&x.CreatedAt<end);
        }
        return q;
    }
    public static HistoryPageData Read(Books db,HistoryFilter filter,HistoryCursor? cursor,bool count,int size=PageSize)
    {
        if(size<1||size>100)throw new ArgumentOutOfRangeException(nameof(size));
        var rows=Filter(db,filter,cursor).OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id).Take(size+1).ToList();
        bool more=rows.Count>size;
        if(more)rows.RemoveAt(size);
        return new(rows,more?new(rows[^1].CreatedAt,rows[^1].Id):null,count?Filter(db,filter).Count():null);
    }
    public static IQueryable<Entry> ActiveRows(Books db,long id)
    {
        // Locate the last zero with the partial index; no entire active cycle is loaded.
        var zero=db.Transactions.AsNoTracking().Where(x=>x.CustomerId==id&&x.BalanceAfter==0)
            .OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id)
            .Select(x=>new {x.CreatedAt,x.Id}).FirstOrDefault();
        IQueryable<Entry> q=db.Transactions.AsNoTracking().Where(x=>x.CustomerId==id);
        if(zero!=null)q=q.Where(x=>x.CreatedAt>zero.CreatedAt||x.CreatedAt==zero.CreatedAt&&x.Id>zero.Id);
        return q;
    }
    public static CycleData Cycle(Books db,long id)
    {
        var q=ActiveRows(db,id);
        int count=q.Count();
        return new(q.OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id).Take(count<=12?12:6).ToList(),count);
    }
    public static CustomerTotals Totals(Books db,long id)
    {
        var result=db.Transactions.AsNoTracking().Where(x=>x.CustomerId==id).GroupBy(x=>x.CustomerId)
            .Select(g=>new {Debts=g.Sum(x=>x.Type==Kind.Debt?x.Amount:0L),
                Payments=g.Sum(x=>x.Type==Kind.Payment?x.Amount:0L),Count=g.Count()}).SingleOrDefault();
        return result==null?new(0,0,0):new(result.Debts,result.Payments,result.Count);
    }
}
