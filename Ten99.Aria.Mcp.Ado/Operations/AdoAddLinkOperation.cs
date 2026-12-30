using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using System.Text.Json;
using Ten99.Aria.Integration.Ado;

namespace Ten99.Aria.Mcp.Ado.Operations;

/// <summary>
/// Adds a single link between two work items — the other half of link management. The create/update tools can
/// add a <b>parent</b> link only, so dependency (successor/predecessor), related and duplicate links had no
/// write path; this fills that gap and is the symmetric twin of <see cref="AdoRemoveLinkOperation"/>, sharing
/// the same friendly link-type vocabulary. Reads the source's current relations (for the rev guard and to
/// reject an exact duplicate ADO would 400 on), then PATCHes an <c>add /relations/-</c> guarded by a
/// <c>test /rev</c>. The relation url is the target's org-scoped REST url.
/// </summary>
internal sealed class AdoAddLinkOperation : AdoOperationBase
{
	public async Task<CallToolResult> Execute(
		IConfiguration config,
		HttpClient httpClient,
		int id,
		int targetId,
		string linkType = "related",
		string? comment = null)
	{
		try
		{
			if (id == targetId)
				return Failure("add_link", "A work item cannot be linked to itself (id and targetId are the same).", config);

			AdoOrg org = ResolveOrg(config);
			string rel = ResolveRel(linkType);
			string orgBaseUrl = $"{OrgBase}/{Uri.EscapeDataString(org.OrgName)}";

			// Relations come back only under $expand; use the read for both the rev guard and duplicate detection.
			ApiResult get = await SendAsync(config, httpClient, HttpMethod.Get, $"_apis/wit/workitems/{id}", org,
				query: [new KeyValuePair<string, string>("$expand", "relations")]);
			if (!get.Ok)
				return ApiError("add_link", get, config);

			using JsonDocument doc = JsonDocument.Parse(get.Body);
			JsonElement root = doc.RootElement;
			int? rev = root.TryGetProperty("rev", out JsonElement revEl) && revEl.ValueKind == JsonValueKind.Number
				? revEl.GetInt32()
				: null;

			if (root.TryGetProperty("relations", out JsonElement rels) && rels.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement r in rels.EnumerateArray())
				{
					string? rRel = r.TryGetProperty("rel", out JsonElement rk) ? rk.GetString() : null;
					string? rUrl = r.TryGetProperty("url", out JsonElement ru) ? ru.GetString() : null;
					if (string.Equals(rRel, rel, StringComparison.OrdinalIgnoreCase) && TailId(rUrl) == targetId)
						return Failure("add_link",
							$"A '{rel}' link from work item {id} to {targetId} already exists (linkType '{linkType}').", config);
				}
			}

			JsonPatch patch = new();
			if (rev is int currentRev)
				patch.TestRev(currentRev);
			patch.AddRelation(orgBaseUrl, rel, targetId, comment);

			ApiResult res = await SendAsync(config, httpClient, HttpMethod.Patch, $"_apis/wit/workitems/{id}", org,
				patch.Serialize(), contentType: "application/json-patch+json");
			if (!res.Ok)
				return ApiError("add_link", res, config);

			using JsonDocument resDoc = JsonDocument.Parse(res.Body);
			return Json(WorkItemProjection.Ack(resDoc.RootElement), config);
		}
		catch (Exception ex)
		{
			return Failure("add_link", ex.Message, config);
		}
	}
}
