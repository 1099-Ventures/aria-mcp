using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using Ten99.Aria.Integration.Ado;

namespace Ten99.Aria.Mcp.Ado.Operations;

/// <summary>
/// MCP shim over <see cref="AdoIterationClient.CreateAsync"/>: creates (or updates) an iteration
/// classification node and projects the lean ack <c>{id, identifier, name, path, startDate, finishDate, url}</c>.
/// </summary>
internal sealed class AdoIterationCreateOperation : AdoOperationBase
{
	public async Task<CallToolResult> Execute(
		IConfiguration config,
		HttpClient httpClient,
		string project,
		string name,
		string? parentPath = null,
		string? startDate = null,
		string? finishDate = null)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(project)) return Failure("iteration_create", "project is required.", config);
			if (string.IsNullOrWhiteSpace(name)) return Failure("iteration_create", "name is required.", config);

			AdoOrg org = ResolveOrg(config);
			AdoIterationNode node = await IterationClient(config, httpClient)
				.CreateAsync(org, project, name, parentPath, startDate, finishDate);
			return Json(IterationProjections.NodeAck(node), config);
		}
		catch (AdoApiException ex) { return ApiError("iteration_create", ex, config); }
		catch (Exception ex) { return Failure("iteration_create", ex.Message, config); }
	}
}
