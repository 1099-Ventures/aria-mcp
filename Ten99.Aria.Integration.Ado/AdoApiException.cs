using System.Net;

namespace Ten99.Aria.Integration.Ado;

/// <summary>
/// Thrown when an Azure DevOps REST call returns a non-success status. Carries the status and the raw
/// response body so a consumer (e.g. the MCP) can project the vendor's error message in its own shape.
/// </summary>
public sealed class AdoApiException(string operation, HttpStatusCode status, string body)
	: Exception($"ADO {operation} failed with status {(int)status}.")
{
	public string Operation { get; } = operation;
	public HttpStatusCode Status { get; } = status;
	public string Body { get; } = body;
}
