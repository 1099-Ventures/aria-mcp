using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using Ten99.Aria.Integration.Ado;

namespace Ten99.Aria.Mcp.Ado.Operations;

/// <summary>
/// MCP shim over <see cref="AdoIterationClient.ListTeamAsync"/>: lists the iterations a team has selected
/// onto its backlog (not the project tree). Returns <c>{count, items[]}</c> where each item is
/// <c>{id, name, path, startDate, finishDate, timeFrame}</c>.
/// </summary>
internal sealed class AdoIterationListTeamOperation : AdoOperationBase
{
	public async Task<CallToolResult> Execute(
		IConfiguration config,
		HttpClient httpClient,
		string project,
		string team,
		string? timeframe = null)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(project)) return Failure("iteration_list_team", "project is required.", config);
			if (string.IsNullOrWhiteSpace(team)) return Failure("iteration_list_team", "team is required.", config);

			AdoOrg org = ResolveOrg(config);
			IReadOnlyList<AdoTeamIteration> teamIterations = await IterationClient(config, httpClient)
				.ListTeamAsync(org, project, team, timeframe);
			List<Dictionary<string, object?>> items = teamIterations.Select(IterationProjections.TeamIteration).ToList();
			return Json(new { count = items.Count, items }, config);
		}
		catch (AdoApiException ex) { return ApiError("iteration_list_team", ex, config); }
		catch (Exception ex) { return Failure("iteration_list_team", ex.Message, config); }
	}
}
