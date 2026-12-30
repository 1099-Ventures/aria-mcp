using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using Ten99.Aria.Integration.Ado;

namespace Ten99.Aria.Mcp.Ado.Operations;

/// <summary>
/// MCP shim over <see cref="AdoIterationClient.ListAsync"/>: lists a project's iteration nodes as a tree.
/// Returns <c>{count, items[]}</c> where count is the number of top-level iterations and each item is
/// <c>{id, identifier, name, path, hasChildren, startDate, finishDate, children[]}</c>.
/// </summary>
internal sealed class AdoIterationListOperation : AdoOperationBase
{
	public async Task<CallToolResult> Execute(IConfiguration config, HttpClient httpClient, string project, int depth = 5)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(project)) return Failure("iteration_list", "project is required.", config);

			AdoOrg org = ResolveOrg(config);
			IReadOnlyList<AdoIterationNode> nodes = await IterationClient(config, httpClient).ListAsync(org, project, depth);
			List<Dictionary<string, object?>> items = nodes.Select(IterationProjections.NodeTree).ToList();
			return Json(new { count = items.Count, items }, config);
		}
		catch (AdoApiException ex) { return ApiError("iteration_list", ex, config); }
		catch (Exception ex) { return Failure("iteration_list", ex.Message, config); }
	}
}
