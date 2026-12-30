using System.Text.Json;

namespace Ten99.Aria.Integration.Ado;

/// <summary>
/// Iteration (sprint) operations over the classification-nodes and team-settings APIs, returning plain
/// DTOs. Wraps an <see cref="AdoRestClient"/> so it is consumable by any .NET caller — the ADO MCP
/// projects these DTOs to its lean tool responses, and the headless sprint scheduler drives
/// <see cref="EnsureIterationsAsync"/> directly. Non-success responses throw <see cref="AdoApiException"/>.
/// </summary>
public sealed class AdoIterationClient
{
	readonly AdoRestClient _rest;

	public AdoIterationClient(AdoRestClient rest) => _rest = rest;

	/// <summary>Creates (or updates, when the name already exists) an iteration node, optionally nested
	/// under <paramref name="parentPath"/> (relative to the project, no leading project name).</summary>
	public async Task<AdoIterationNode> CreateAsync(
		AdoOrg org, string project, string name, string? parentPath = null,
		string? startDate = null, string? finishDate = null, CancellationToken ct = default)
	{
		var attributes = (startDate is null && finishDate is null) ? null : new { startDate, finishDate };
		string body = JsonSerializer.Serialize(new { name, attributes }, AdoRestClient.JsonRequestOptions);
		string basePath = $"{Uri.EscapeDataString(project)}/_apis/wit/classificationnodes/iterations";
		string path = string.IsNullOrWhiteSpace(parentPath) ? basePath : $"{basePath}/{EscapePath(parentPath)}";

		AdoApiResult r = await _rest.SendAsync(HttpMethod.Post, path, org, body, ct: ct);
		if (!r.Ok) throw new AdoApiException("iteration_create", r.Status, r.Body);
		using JsonDocument doc = JsonDocument.Parse(r.Body);
		return ParseNode(doc.RootElement);
	}

	/// <summary>Lists a project's iteration nodes as a tree; returns the top-level iterations (the project
	/// root's children), each with its descendants populated to <paramref name="depth"/>.</summary>
	public async Task<IReadOnlyList<AdoIterationNode>> ListAsync(AdoOrg org, string project, int depth = 5, CancellationToken ct = default)
	{
		string path = $"{Uri.EscapeDataString(project)}/_apis/wit/classificationnodes/iterations";
		AdoApiResult r = await _rest.SendAsync(HttpMethod.Get, path, org, query: [new("$depth", depth.ToString())], ct: ct);
		if (!r.Ok) throw new AdoApiException("iteration_list", r.Status, r.Body);

		using JsonDocument doc = JsonDocument.Parse(r.Body);
		List<AdoIterationNode> items = [];
		if (doc.RootElement.TryGetProperty("children", out JsonElement children) && children.ValueKind == JsonValueKind.Array)
			foreach (JsonElement child in children.EnumerateArray())
				items.Add(ParseNode(child, withChildren: true));
		return items;
	}

	/// <summary>Updates an iteration node addressed by its relative <paramref name="path"/> — renames and/or
	/// re-dates it.</summary>
	public async Task<AdoIterationNode> UpdateAsync(
		AdoOrg org, string project, string path, string? name = null,
		string? startDate = null, string? finishDate = null, CancellationToken ct = default)
	{
		var attributes = (startDate is null && finishDate is null) ? null : new { startDate, finishDate };
		string body = JsonSerializer.Serialize(new { name, attributes }, AdoRestClient.JsonRequestOptions);
		string url = $"{Uri.EscapeDataString(project)}/_apis/wit/classificationnodes/iterations/{EscapePath(path)}";

		AdoApiResult r = await _rest.SendAsync(HttpMethod.Patch, url, org, body, ct: ct);
		if (!r.Ok) throw new AdoApiException("iteration_update", r.Status, r.Body);
		using JsonDocument doc = JsonDocument.Parse(r.Body);
		return ParseNode(doc.RootElement);
	}

	/// <summary>Deletes an iteration node by relative <paramref name="path"/>. ADO requires
	/// <paramref name="reclassifyId"/> when the node still has work items scheduled against it.</summary>
	public async Task DeleteAsync(AdoOrg org, string project, string path, int? reclassifyId = null, CancellationToken ct = default)
	{
		string url = $"{Uri.EscapeDataString(project)}/_apis/wit/classificationnodes/iterations/{EscapePath(path)}";
		IEnumerable<KeyValuePair<string, string>>? query = reclassifyId is int rid
			? [new("$reclassifyId", rid.ToString())]
			: null;

		AdoApiResult r = await _rest.SendAsync(HttpMethod.Delete, url, org, query: query, ct: ct);
		if (!r.Ok) throw new AdoApiException("iteration_delete", r.Status, r.Body);
	}

	/// <summary>Adds an existing iteration to a team's backlog iterations. <paramref name="identifier"/> is
	/// the iteration node's GUID identifier.</summary>
	public async Task<AdoTeamIteration> AssignTeamAsync(AdoOrg org, string project, string team, string identifier, CancellationToken ct = default)
	{
		string body = JsonSerializer.Serialize(new { id = identifier }, AdoRestClient.JsonRequestOptions);
		string path = $"{Uri.EscapeDataString(project)}/{Uri.EscapeDataString(team)}/_apis/work/teamsettings/iterations";

		AdoApiResult r = await _rest.SendAsync(HttpMethod.Post, path, org, body, ct: ct);
		if (!r.Ok) throw new AdoApiException("iteration_assign_team", r.Status, r.Body);
		using JsonDocument doc = JsonDocument.Parse(r.Body);
		return ParseTeamIteration(doc.RootElement);
	}

	/// <summary>Lists the iterations a team has selected onto its backlog (not the project tree), optionally
	/// filtered with <paramref name="timeframe"/> (e.g. <c>current</c>).</summary>
	public async Task<IReadOnlyList<AdoTeamIteration>> ListTeamAsync(AdoOrg org, string project, string team, string? timeframe = null, CancellationToken ct = default)
	{
		string path = $"{Uri.EscapeDataString(project)}/{Uri.EscapeDataString(team)}/_apis/work/teamsettings/iterations";
		IEnumerable<KeyValuePair<string, string>>? query = string.IsNullOrWhiteSpace(timeframe)
			? null
			: [new("$timeframe", timeframe)];

		AdoApiResult r = await _rest.SendAsync(HttpMethod.Get, path, org, query: query, ct: ct);
		if (!r.Ok) throw new AdoApiException("iteration_list_team", r.Status, r.Body);

		using JsonDocument doc = JsonDocument.Parse(r.Body);
		List<AdoTeamIteration> items = [];
		if (doc.RootElement.TryGetProperty("value", out JsonElement value) && value.ValueKind == JsonValueKind.Array)
			foreach (JsonElement node in value.EnumerateArray())
				items.Add(ParseTeamIteration(node));
		return items;
	}

	/// <summary>
	/// Reconciles a desired set of iterations: ensures each exists as a project iteration node (creating the
	/// missing ones under <paramref name="parentPath"/>) and is assigned to <paramref name="team"/>. Idempotent
	/// — matches existing iterations by name, so a re-run with the same set creates and assigns nothing new.
	/// This is the mechanism; the caller (e.g. the sprint scheduler) owns the cadence policy that builds the
	/// desired specs (durations, Monday alignment, naming).
	/// </summary>
	public async Task<EnsureIterationsResult> EnsureIterationsAsync(
		AdoOrg org, string project, string? parentPath, string team,
		IReadOnlyList<AdoIterationSpec> desired, CancellationToken ct = default)
	{
		List<string> created = [], assigned = [], present = [];

		IReadOnlyList<AdoIterationNode> tree = await ListAsync(org, project, depth: 10, ct);
		IReadOnlyList<AdoIterationNode> siblings = ChildrenAt(tree, parentPath);
		Dictionary<string, AdoIterationNode> byName = new(StringComparer.OrdinalIgnoreCase);
		foreach (AdoIterationNode n in siblings)
			if (n.Name is not null)
				byName[n.Name] = n;

		IReadOnlyList<AdoTeamIteration> teamIterations = await ListTeamAsync(org, project, team, null, ct);
		HashSet<string> onTeam = new(teamIterations.Where(t => t.Id is not null).Select(t => t.Id!), StringComparer.OrdinalIgnoreCase);

		foreach (AdoIterationSpec spec in desired)
		{
			AdoIterationNode node;
			if (byName.TryGetValue(spec.Name, out AdoIterationNode? existing))
			{
				node = existing;
				present.Add(spec.Name);
			}
			else
			{
				node = await CreateAsync(org, project, spec.Name, parentPath, spec.StartDate, spec.FinishDate, ct);
				created.Add(spec.Name);
			}

			if (node.Identifier is string id && !onTeam.Contains(id))
			{
				await AssignTeamAsync(org, project, team, id, ct);
				assigned.Add(spec.Name);
				onTeam.Add(id);
			}
		}

		return new EnsureIterationsResult(created, assigned, present);
	}

	/// <summary>The children at a relative <paramref name="parentPath"/> (the top level when null), descending
	/// the tree by name segment.</summary>
	static IReadOnlyList<AdoIterationNode> ChildrenAt(IReadOnlyList<AdoIterationNode> topLevel, string? parentPath)
	{
		if (string.IsNullOrWhiteSpace(parentPath))
			return topLevel;

		IReadOnlyList<AdoIterationNode> level = topLevel;
		AdoIterationNode? match = null;
		foreach (string seg in parentPath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			match = level.FirstOrDefault(n => string.Equals(n.Name, seg, StringComparison.OrdinalIgnoreCase));
			if (match is null)
				return [];
			level = match.Children;
		}
		return match?.Children ?? [];
	}

	static AdoIterationNode ParseNode(JsonElement node, bool withChildren = false)
	{
		List<AdoIterationNode> children = [];
		if (withChildren && node.TryGetProperty("children", out JsonElement kids) && kids.ValueKind == JsonValueKind.Array)
			foreach (JsonElement child in kids.EnumerateArray())
				children.Add(ParseNode(child, withChildren: true));

		string? start = null, finish = null;
		if (node.TryGetProperty("attributes", out JsonElement attrs) && attrs.ValueKind == JsonValueKind.Object)
		{
			start = Str(attrs, "startDate");
			finish = Str(attrs, "finishDate");
		}

		return new AdoIterationNode
		{
			Id = Num(node, "id"),
			Identifier = Str(node, "identifier"),
			Name = Str(node, "name"),
			Path = Str(node, "path"),
			HasChildren = node.TryGetProperty("hasChildren", out JsonElement hc) && hc.ValueKind is JsonValueKind.True or JsonValueKind.False
				? hc.GetBoolean() : null,
			StartDate = start,
			FinishDate = finish,
			Url = Str(node, "url"),
			Children = children,
		};
	}

	static AdoTeamIteration ParseTeamIteration(JsonElement node)
	{
		string? start = null, finish = null, timeFrame = null;
		if (node.TryGetProperty("attributes", out JsonElement attrs) && attrs.ValueKind == JsonValueKind.Object)
		{
			start = Str(attrs, "startDate");
			finish = Str(attrs, "finishDate");
			timeFrame = Str(attrs, "timeFrame");
		}
		return new AdoTeamIteration
		{
			Id = Str(node, "id"),
			Name = Str(node, "name"),
			Path = Str(node, "path"),
			StartDate = start,
			FinishDate = finish,
			TimeFrame = timeFrame,
			Url = Str(node, "url"),
		};
	}

	/// <summary>Escapes each path segment while preserving the <c>/</c> separators.</summary>
	static string EscapePath(string path)
		=> string.Join('/', path.Trim('/').Split('/').Select(Uri.EscapeDataString));

	static string? Str(JsonElement obj, string name)
		=> obj.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;

	static int? Num(JsonElement obj, string name)
		=> obj.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.Number ? e.GetInt32() : null;
}
