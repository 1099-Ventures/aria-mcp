namespace Ten99.Aria.Integration.Ado;

/// <summary>A project iteration (sprint) classification node, as returned by the classification-nodes API.</summary>
public sealed class AdoIterationNode
{
	/// <summary>Numeric node id.</summary>
	public int? Id { get; init; }

	/// <summary>GUID identifier — the value used to assign the iteration to a team.</summary>
	public string? Identifier { get; init; }

	public string? Name { get; init; }

	/// <summary>Backslash-rooted classification path, e.g. <c>\Project\Iteration\Release 1\Sprint A</c>.</summary>
	public string? Path { get; init; }

	public bool? HasChildren { get; init; }
	public string? StartDate { get; init; }
	public string? FinishDate { get; init; }
	public string? Url { get; init; }

	/// <summary>Child iterations, when the node was read as a tree.</summary>
	public IReadOnlyList<AdoIterationNode> Children { get; init; } = [];
}

/// <summary>An iteration selected onto a team's backlog (the team-settings iterations API).</summary>
public sealed class AdoTeamIteration
{
	/// <summary>The team-iteration GUID (equals the node <see cref="AdoIterationNode.Identifier"/>).</summary>
	public string? Id { get; init; }

	public string? Name { get; init; }
	public string? Path { get; init; }
	public string? StartDate { get; init; }
	public string? FinishDate { get; init; }
	public string? TimeFrame { get; init; }
	public string? Url { get; init; }
}

/// <summary>A desired iteration for <see cref="AdoIterationClient.EnsureIterationsAsync"/>: a name and
/// optional ISO-8601 start/finish dates. The caller computes the cadence; the client reconciles.</summary>
public sealed record AdoIterationSpec(string Name, string? StartDate = null, string? FinishDate = null);

/// <summary>Outcome of <see cref="AdoIterationClient.EnsureIterationsAsync"/>: which iterations were
/// created, which were newly assigned to the team, and which already existed (by name).</summary>
public sealed record EnsureIterationsResult(
	IReadOnlyList<string> Created,
	IReadOnlyList<string> AssignedToTeam,
	IReadOnlyList<string> AlreadyPresent);
