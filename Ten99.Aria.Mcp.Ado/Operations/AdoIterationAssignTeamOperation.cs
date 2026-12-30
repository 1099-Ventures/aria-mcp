using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using Ten99.Aria.Integration.Ado;

namespace Ten99.Aria.Mcp.Ado.Operations;

/// <summary>
/// MCP shim over <see cref="AdoIterationClient.AssignTeamAsync"/>: adds an existing iteration to a team's
/// backlog iterations. Returns a lean ack <c>{id, name, path, url}</c> for the team iteration.
/// </summary>
internal sealed class AdoIterationAssignTeamOperation : AdoOperationBase
{
	public async Task<CallToolResult> Execute(
		IConfiguration config,
		HttpClient httpClient,
		string project,
		string team,
		string identifier)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(project)) return Failure("iteration_assign_team", "project is required.", config);
			if (string.IsNullOrWhiteSpace(team)) return Failure("iteration_assign_team", "team is required.", config);
			if (string.IsNullOrWhiteSpace(identifier)) return Failure("iteration_assign_team", "identifier is required (the iteration's GUID identifier from iteration_list).", config);

			AdoOrg org = ResolveOrg(config);
			AdoTeamIteration team_iteration = await IterationClient(config, httpClient)
				.AssignTeamAsync(org, project, team, identifier);
			return Json(IterationProjections.TeamAssignAck(team_iteration), config);
		}
		catch (AdoApiException ex) { return ApiError("iteration_assign_team", ex, config); }
		catch (Exception ex) { return Failure("iteration_assign_team", ex.Message, config); }
	}
}
