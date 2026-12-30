namespace Ten99.Aria.Mcp.Codecks.Models;

/// <summary>Request to add cards to, or remove cards from, a specific user's hand (the hand queue).</summary>
internal class CodecksHandQueueRequest
{
	public string UserId { get; set; } = string.Empty;
	public string[] CardIds { get; set; } = [];
}
