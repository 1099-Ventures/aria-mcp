using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using Ten99.Aria.Integration.Ado;

namespace Ten99.Aria.Mcp.Ado.Operations;

/// <summary>
/// MCP shim over <see cref="AdoIterationClient.UpdateAsync"/>: renames and/or re-dates an iteration node
/// addressed by its relative path. Returns the same lean ack as create.
/// </summary>
internal sealed class AdoIterationUpdateOperation : AdoOperationBase
{
	public async Task<CallToolResult> Execute(
		IConfiguration config,
		HttpClient httpClient,
		string project,
		string path,
		string? name = null,
		string? startDate = null,
		string? finishDate = null)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(project)) return Failure("iteration_update", "project is required.", config);
			if (string.IsNullOrWhiteSpace(path)) return Failure("iteration_update", "path is required (the iteration's relative path, e.g. 'Release 1/Sprint A').", config);
			if (name is null && startDate is null && finishDate is null)
				return Failure("iteration_update", "Nothing to update — supply a new name and/or startDate/finishDate.", config);

			AdoOrg org = ResolveOrg(config);
			AdoIterationNode node = await IterationClient(config, httpClient)
				.UpdateAsync(org, project, path, name, startDate, finishDate);
			return Json(IterationProjections.NodeAck(node), config);
		}
		catch (AdoApiException ex) { return ApiError("iteration_update", ex, config); }
		catch (Exception ex) { return Failure("iteration_update", ex.Message, config); }
	}
}
