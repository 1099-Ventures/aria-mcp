using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using System.Text.Json;
using Ten99.Aria.Integration.Ado;

namespace Ten99.Aria.Mcp.Ado.Operations;

/// <summary>
/// <c>pipelines_build</c> — builds/runs of a project. Actions: <c>list</c> (filter by definitions
/// ids or definition name, status, result, branch), <c>get_status</c> (a build's status/result),
/// <c>get_changes</c> (commits + work items in a build), <c>wait</c> (block until a build completes
/// or a timeout elapses). Lean build projection (ADO #438, US 756).
/// </summary>
internal sealed class AdoBuildOperation : AdoOperationBase
{
	public async Task<CallToolResult> Execute(
		IConfiguration config, HttpClient httpClient, string action, string project, int? buildId,
		string? definitions, string? statusFilter, string? resultFilter, string? branchName, int? top, string? queryOrder,
		string? definitionName = null, int? pollSeconds = null, int? timeoutSeconds = null, CancellationToken ct = default)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(project))
				return Failure("pipelines_build", "project is required.", config);

			AdoOrg org = ResolveOrg(config);
			string prefix = $"{Uri.EscapeDataString(project)}/";

			switch (action)
			{
				case "list":
					// Explicit definition ids win. Otherwise, if a name was given, resolve it to ids
					// (ADO's build-list API filters by id only, so a name would otherwise be dropped).
					string? defs = definitions;
					if (string.IsNullOrWhiteSpace(defs) && !string.IsNullOrWhiteSpace(definitionName))
					{
						List<int> ids = await ResolveDefinitionIdsAsync(config, httpClient, org, prefix, definitionName);
						if (ids.Count == 0)
							return Json(new { count = 0, builds = Array.Empty<object>(),
								note = $"No build definitions matched name '{definitionName}'." }, config);
						defs = string.Join(',', ids);
					}

					List<KeyValuePair<string, string>> q = [];
					if (!string.IsNullOrWhiteSpace(defs)) q.Add(new("definitions", defs));
					if (!string.IsNullOrWhiteSpace(statusFilter)) q.Add(new("statusFilter", statusFilter));
					if (!string.IsNullOrWhiteSpace(resultFilter)) q.Add(new("resultFilter", resultFilter));
					if (!string.IsNullOrWhiteSpace(branchName)) q.Add(new("branchName", branchName));
					if (!string.IsNullOrWhiteSpace(queryOrder)) q.Add(new("queryOrder", queryOrder));
					q.Add(new("$top", (top is > 0 ? top.Value : 20).ToString()));
					ApiResult l = await SendAsync(config, httpClient, HttpMethod.Get, $"{prefix}_apis/build/builds", org, query: q);
					if (!l.Ok) return ApiError("pipelines_build", l, config);
					return Json(new { count = ProjectList(l.Body, PipelineProjection.CompactBuild, out List<object> builds), builds }, config);

				case "get_status":
					if (buildId is null) return Failure("pipelines_build", "buildId is required for get_status.", config);
					ApiResult g = await SendAsync(config, httpClient, HttpMethod.Get, $"{prefix}_apis/build/builds/{buildId}", org);
					if (!g.Ok) return ApiError("pipelines_build", g, config);
					using (JsonDocument doc = JsonDocument.Parse(g.Body))
						return Json(PipelineProjection.CompactBuild(doc.RootElement), config);

				case "get_changes":
					if (buildId is null) return Failure("pipelines_build", "buildId is required for get_changes.", config);
					List<KeyValuePair<string, string>> cq = [new("$top", (top is > 0 ? top.Value : 50).ToString())];
					ApiResult c = await SendAsync(config, httpClient, HttpMethod.Get, $"{prefix}_apis/build/builds/{buildId}/changes", org, query: cq);
					if (!c.Ok) return ApiError("pipelines_build", c, config);
					return Json(new { changes = RawValueArray(c.Body) }, config);

				case "wait":
					if (buildId is null) return Failure("pipelines_build", "buildId is required for wait.", config);
					// Bounded server-side poll: the MCP is stdio request/response, so there is no push.
					// Defaults 10s poll / 120s timeout, hard-capped at 300s so the call cannot outlive a
					// client's tool timeout. On timeout we return the current status so the caller re-waits.
					int poll = Math.Clamp(pollSeconds is > 0 ? pollSeconds.Value : 10, 1, 60);
					int timeout = Math.Clamp(timeoutSeconds is > 0 ? timeoutSeconds.Value : 120, 1, 300);
					DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(timeout);
					string buildPath = $"{prefix}_apis/build/builds/{buildId}";
					while (true)
					{
						ApiResult w = await SendAsync(config, httpClient, HttpMethod.Get, buildPath, org);
						if (!w.Ok) return ApiError("pipelines_build", w, config);
						Dictionary<string, object?> build;
						using (JsonDocument wdoc = JsonDocument.Parse(w.Body))
							build = PipelineProjection.CompactBuild(wdoc.RootElement);
						// ADO build status is "completed" once it is terminal (succeeded/failed/canceled
						// land in result). Anything else (notStarted/inProgress/cancelling/postponed) runs on.
						if (string.Equals(build["status"] as string, "completed", StringComparison.OrdinalIgnoreCase))
							return Json(build, config);
						if (DateTimeOffset.UtcNow >= deadline)
							return Json(new { timedOut = true, timeoutSeconds = timeout, status = build["status"], build,
								note = "Build has not completed within the timeout. Call wait again to keep watching." }, config);
						try { await Task.Delay(TimeSpan.FromSeconds(poll), ct); }
						catch (OperationCanceledException) { return Failure("pipelines_build", "wait canceled.", config); }
					}

				default:
					return Failure("pipelines_build", $"Unknown action '{action}'. Use list|get_status|get_changes|wait.", config);
			}
		}
		catch (Exception ex)
		{
			return Failure("pipelines_build", ex.Message, config);
		}
	}

	/// <summary>Resolve a definition name to its build-definition id(s). ADO's name filter takes a
	/// <c>*</c> wildcard, so we query with <c>*name*</c> and re-check with a case-insensitive contains
	/// to keep the match predictable. Returns an empty list when nothing matches.</summary>
	static async Task<List<int>> ResolveDefinitionIdsAsync(
		IConfiguration config, HttpClient httpClient, AdoOrg org, string prefix, string name)
	{
		List<int> ids = [];
		List<KeyValuePair<string, string>> dq = [new("name", $"*{name}*"), new("$top", "200")];
		ApiResult d = await SendAsync(config, httpClient, HttpMethod.Get, $"{prefix}_apis/build/definitions", org, query: dq);
		if (!d.Ok || string.IsNullOrWhiteSpace(d.Body)) return ids;
		using JsonDocument doc = JsonDocument.Parse(d.Body);
		if (doc.RootElement.TryGetProperty("value", out JsonElement v) && v.ValueKind == JsonValueKind.Array)
			foreach (JsonElement e in v.EnumerateArray())
				if (e.TryGetProperty("name", out JsonElement ne) && ne.ValueKind == JsonValueKind.String
					&& ne.GetString() is string dn && dn.Contains(name, StringComparison.OrdinalIgnoreCase)
					&& e.TryGetProperty("id", out JsonElement ide) && ide.TryGetInt32(out int id))
					ids.Add(id);
		return ids;
	}

	internal static int ProjectList(string body, Func<JsonElement, Dictionary<string, object?>> project, out List<object> items)
	{
		items = [];
		// ADO returns 204 No Content (empty body) when the collection is empty, e.g. a build that
		// failed at compile and produced no logs. Short-circuit before parsing: empty means zero items.
		if (string.IsNullOrWhiteSpace(body))
			return 0;
		using JsonDocument doc = JsonDocument.Parse(body);
		if (doc.RootElement.TryGetProperty("value", out JsonElement v) && v.ValueKind == JsonValueKind.Array)
			foreach (JsonElement e in v.EnumerateArray())
				items.Add(project(e));
		return items.Count;
	}

	static List<object> RawValueArray(string body)
	{
		List<object> list = [];
		using JsonDocument doc = JsonDocument.Parse(body);
		if (doc.RootElement.TryGetProperty("value", out JsonElement v) && v.ValueKind == JsonValueKind.Array)
			foreach (JsonElement e in v.EnumerateArray())
			{
				Dictionary<string, object?> row = new()
				{
					["id"] = e.TryGetProperty("id", out JsonElement id) ? id.ToString() : null,
					["message"] = e.TryGetProperty("message", out JsonElement m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null,
					["author"] = e.TryGetProperty("author", out JsonElement a) && a.TryGetProperty("displayName", out JsonElement dn) ? dn.GetString() : null,
					["type"] = e.TryGetProperty("type", out JsonElement t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null,
				};
				list.Add(row);
			}
		return list;
	}
}
