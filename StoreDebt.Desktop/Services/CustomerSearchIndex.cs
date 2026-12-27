using System.Text;

namespace StoreDebt;

// Immutable in-memory index rebuilt with the dashboard after a save or restore.
// The first character maps to name-word positions, so typing a prefix does not
// scan the ledger or repeatedly normalize every customer.
public sealed class CustomerSearchIndex
{
    sealed record Candidate(Customer Person,string[] Words,string Phone,string Address);
    readonly Candidate[] customers;
    readonly IReadOnlyList<Customer> people;
    readonly Dictionary<char,SortedDictionary<int,List<Candidate>>> prefixes=[];
    public CustomerSearchIndex(IReadOnlyList<Customer> people)
    {
        this.people=people;
        customers=people.Select(p=>new Candidate(p,WordsOf(p.Name),PhoneDigits(p.Phone),Normalize(p.Address))).ToArray();
        foreach(var person in customers)
            for(int position=0;position<person.Words.Length;position++)
            {
                char first=person.Words[position][0];
                if(!prefixes.TryGetValue(first,out var groups))prefixes[first]=groups=new();
                if(!groups.TryGetValue(position,out var group))groups[position]=group=new();
                group.Add(person);
            }
    }
    public static string Normalize(string? input)
    {
        if(string.IsNullOrEmpty(input))return "";
        var result=new StringBuilder(input.Length);
        foreach(char c in Digits(input.Normalize(NormalizationForm.FormKC)))
        {
            if(c=='\u0640'||char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or
                UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format)continue;
            char ch=c switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ'=>'ا',
                'ى'=>'ي',
                _=>char.ToLowerInvariant(c)
            };
            if(char.IsLetterOrDigit(ch))result.Append(ch);
            else if(result.Length>0&&result[^1]!=' ')result.Append(' ');
        }
        return result.ToString().TrimEnd();
    }
    static string[] WordsOf(string? value)=>Normalize(value).Split(' ',StringSplitOptions.RemoveEmptyEntries);
    static string PhoneDigits(string? value)=>string.Concat(Digits(value).Where(char.IsAsciiDigit));
    public IReadOnlyList<Customer> Find(string? input)
    {
        var words=WordsOf(input);
        if(words.Length==0)return people;
        string text=string.Join(" ",words);
        // Numeric input primarily means a telephone number. Spaces and hyphens
        // in either the stored phone or the query do not prevent a match.
        bool numeric=words.All(w=>w.All(char.IsAsciiDigit));
        if(numeric)
        {
            string number=string.Concat(words);
            var phones=customers.Where(x=>x.Phone.Contains(number,StringComparison.Ordinal)).Select(x=>x.Person).ToArray();
            if(phones.Length>0)return phones;
        }
        if(prefixes.TryGetValue(words[0][0],out var ranks))
        {
            foreach(var (position,candidates) in ranks)
            {
                var matches=new List<Customer>();
                foreach(var person in candidates)
                {
                    if(position+words.Length>person.Words.Length)continue;
                    bool match=true;
                    for(int i=0;i<words.Length;i++)
                        if(!person.Words[position+i].StartsWith(words[i],StringComparison.Ordinal)){match=false;break;}
                    if(match)matches.Add(person.Person);
                }
                // A later name is considered only if no earlier name matches.
                if(matches.Count>0)return matches;
            }
        }
        // Do not show unrelated people for a single letter found in an address.
        // Multi-letter address queries remain supported when no name matches.
        return text.Length>=2?customers.Where(x=>x.Address.Contains(text,StringComparison.Ordinal)).Select(x=>x.Person).ToArray():[];
    }
    public HistoryFilter ResolveHistory(HistoryFilter filter)
    {
        if(!filter.All||filter.CustomerId!=null||filter.MatchedCustomerIds!=null)return filter;
        string text=Normalize(filter.Term);
        if(text.Length==0)return filter with {Term=""};
        var ids=Find(filter.Term).Select(p=>p.Id).ToArray();
        return filter with {MatchedCustomerIds=ids,SearchMovementText=ids.Length==0&&text.Length>=2};
    }
}
