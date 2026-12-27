namespace Condomix.Domain;

/// <summary>What a decision needs to pass. The articles are from the Portuguese Civil Code.</summary>
public enum Majority
{
    /// <summary>Only information or discussion, without a vote.</summary>
    None,
    /// <summary>More than half of the building, or of those present on the second call (art. 1432).</summary>
    Simple,
    /// <summary>Two thirds of the building's value, for example to change its look or the use of a unit (art. 1422).</summary>
    TwoThirds,
    /// <summary>Two thirds of the value and also more than half of the owners (art. 1425).</summary>
    Innovation,
    /// <summary>A simple majority with nobody against, for example to split a unit (art. 1422-A).</summary>
    NoOpposition,
    /// <summary>Everyone. Absent owners can still answer after the meeting (art. 1432).</summary>
    Unanimous,
}

public enum VoteChoice { For, Against, Abstain }
public enum Outcome { Information, Approved, Rejected, NoQuorum, WaitingForAbsent }

/// <summary>One unit in one vote. Informed is the day an absent owner received the decision.</summary>
public record Ballot(Guid PersonId, decimal Permilage, bool Present, VoteChoice? Choice, DateOnly? Informed = null)
{
    /// <summary>Only whole units of permilage count as votes (art. 1430).</summary>
    public int Votes => (int)decimal.Floor(Permilage);
}

public static class Meetings
{
    public const int NoticeDays = 10, InformAbsentDays = 30, AbsentAnswerDays = 90;
    private const decimal Building = 1000, Quarter = 250;

    public static DateOnly LastDayToSend(DateOnly meeting) => meeting.AddDays(-NoticeDays);

    public static Outcome Decide(Majority majority, bool secondCall, IReadOnlyCollection<Ballot> ballots, DateOnly today)
    {
        if (majority == Majority.None) return Outcome.Information;
        var present = ballots.Where(b => b.Present).ToList();
        if (secondCall && present.Sum(b => b.Permilage) < Quarter) return Outcome.NoQuorum;

        var inFavour = present.Where(b => b.Choice == VoteChoice.For).ToList();
        var opposed = present.Any(b => b.Choice == VoteChoice.Against);
        var simple = secondCall ? inFavour.Sum(b => b.Votes) * 2 > present.Sum(b => b.Votes) : inFavour.Sum(b => b.Votes) * 2 > Building;
        var twoThirds = inFavour.Sum(b => b.Permilage) * 3 >= Building * 2;
        return majority switch
        {
            Majority.Simple => Result(simple),
            Majority.TwoThirds => Result(twoThirds),
            Majority.Innovation => Result(twoThirds && MostOwners()),
            Majority.NoOpposition => Result(simple && !opposed),
            _ => Unanimous(),
        };

        static Outcome Result(bool approved) => approved ? Outcome.Approved : Outcome.Rejected;

        bool MostOwners()
        {
            var owners = ballots.GroupBy(b => b.PersonId).ToList();
            return owners.Count(o => o.All(b => b.Present && b.Choice == VoteChoice.For)) * 2 > owners.Count;
        }

        Outcome Unanimous()
        {
            if (inFavour.Count != present.Count || !twoThirds) return Outcome.Rejected;
            var absent = ballots.Where(b => !b.Present).ToList();
            if (absent.Any(b => b.Choice is VoteChoice.Against or VoteChoice.Abstain)) return Outcome.Rejected;
            // Silence for 90 days counts as a yes. A unit without a known owner cannot be told, so the answer stays open.
            var settled = absent.All(b => b.Choice == VoteChoice.For || b.Informed is { } day && day.AddDays(AbsentAnswerDays) < today);
            return settled && ballots.Sum(b => b.Permilage) == Building ? Outcome.Approved : Outcome.WaitingForAbsent;
        }
    }
}
