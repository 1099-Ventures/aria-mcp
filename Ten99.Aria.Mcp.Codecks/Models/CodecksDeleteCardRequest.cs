namespace Ten99.Aria.Mcp.Codecks.Models;

/// <summary>Request to delete a card (by card id), optionally purging its attached files.</summary>
internal class CodecksDeleteCardRequest
{
	public string CardId { get; set; } = string.Empty;
	public bool DeleteFiles { get; set; }
}
