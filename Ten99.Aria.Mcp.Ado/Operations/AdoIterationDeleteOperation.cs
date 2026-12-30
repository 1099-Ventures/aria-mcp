using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using Ten99.Aria.Integration.Ado;

namespace Ten99.Aria.Mcp.Ado.Operations;

/// <summary>
/// MCP shim over <see cref="AdoIterationClient.DeleteAsync"/>: deletes an iteration node by relative path.
/// ADO requires <paramref name="reclassifyId"/> when the node still has work items scheduled against it.
/// Returns a lean ack <c>{success, deletedPath, reclassifyId?}</c>.
/// </summary>
internal sealed class AdoIterationDeleteOperation : AdoOperationBase
{
	public async Task<CallToolResult> Execute(
		IConfiguration config,
		HttpClient httpClient,
		string project,
		string path,
		int? reclassifyId = null)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(project)) return Failure("iteration_delete", "project is required.", config);
			if (string.IsNullOrWhiteSpace(path)) return Failure("iteration_delete", "path is required (the iteration's relative path, e.g. 'Release 1/Sprint A').", config);

			AdoOrg org = ResolveOrg(config);
			await IterationClient(config, httpClient).DeleteAsync(org, project, path, reclassifyId);

			Dictionary<string, object?> ack = new() { ["success"] = true, ["deletedPath"] = path };
			if (reclassifyId is int rid) ack["reclassifyId"] = rid;
			return Json(ack, config);
		}
		catch (AdoApiException ex) { return ApiError("iteration_delete", ex, config); }
		catch (Exception ex) { return Failure("iteration_delete", ex.Message, config); }
	}
}
