using Ten99.Aria.Integration.Ado;

namespace Ten99.Aria.Mcp.Ado.Operations;

/// <summary>
/// Projects the iteration DTOs returned by <see cref="AdoIterationClient"/> onto the exact lean JSON
/// shapes the <c>work_iteration_*</c> tools have always returned. Keeps the projection in one place now
/// that every iteration tool shims onto the library — date/timeframe keys are emitted only when present,
/// matching the prior per-operation behaviour.
/// </summary>
internal static class IterationProjections
{
	/// <summary>Create / update ack: <c>{id, identifier, name, path, url, startDate?, finishDate?}</c>.</summary>
	public static Dictionary<string, object?> NodeAck(AdoIterationNode n)
	{
		Dictionary<string, object?> ack = new()
		{
			["id"] = n.Id,
			["identifier"] = n.Identifier,
			["name"] = n.Name,
			["path"] = n.Path,
			["url"] = n.Url,
		};
		if (n.StartDate is not null) ack["startDate"] = n.StartDate;
		if (n.FinishDate is not null) ack["finishDate"] = n.FinishDate;
		return ack;
	}

	/// <summary>List item (recursive): <c>{id, identifier, name, path, hasChildren, startDate?, finishDate?,
	/// children?[]}</c>.</summary>
	public static Dictionary<string, object?> NodeTree(AdoIterationNode n)
	{
		Dictionary<string, object?> item = new()
		{
			["id"] = n.Id,
			["identifier"] = n.Identifier,
			["name"] = n.Name,
			["path"] = n.Path,
			["hasChildren"] = n.HasChildren,
		};
		if (n.StartDate is not null) item["startDate"] = n.StartDate;
		if (n.FinishDate is not null) item["finishDate"] = n.FinishDate;
		if (n.Children.Count > 0)
			item["children"] = n.Children.Select(NodeTree).Cast<object>().ToList();
		return item;
	}

	/// <summary>Team-assign ack: <c>{id, name, path, url}</c>.</summary>
	public static Dictionary<string, object?> TeamAssignAck(AdoTeamIteration t) => new()
	{
		["id"] = t.Id,
		["name"] = t.Name,
		["path"] = t.Path,
		["url"] = t.Url,
	};

	/// <summary>Team-iteration list item: <c>{id, name, path, startDate?, finishDate?, timeFrame?}</c>.</summary>
	public static Dictionary<string, object?> TeamIteration(AdoTeamIteration t)
	{
		Dictionary<string, object?> item = new()
		{
			["id"] = t.Id,
			["name"] = t.Name,
			["path"] = t.Path,
		};
		if (t.StartDate is not null) item["startDate"] = t.StartDate;
		if (t.FinishDate is not null) item["finishDate"] = t.FinishDate;
		if (t.TimeFrame is not null) item["timeFrame"] = t.TimeFrame;
		return item;
	}
}
