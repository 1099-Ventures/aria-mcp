using System.Text.Json.Serialization;

namespace Ten99.Aria.Mcp.Codecks.Models;

internal class CodecksUpdateCardRequest
{
	/// <summary>
	/// Required: The ID of the card to update
	/// </summary>
	[JsonPropertyName("id")]
	public string CardId { get; set; } = string.Empty;

	/// <summary>
	/// Optional: Card title
	/// </summary>
	[JsonPropertyName("title")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Title { get; set; }

	/// <summary>
	/// Optional: The card content (supports Markdown formatting)
	/// </summary>
	[JsonPropertyName("content")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Content { get; set; }

	/// <summary>
	/// Optional: Card effort/size estimate (must be Fibonacci number)
	/// </summary>
	[JsonPropertyName("effort")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public int? Effort { get; set; }

	/// <summary>
	/// Optional: Card priority ('a' = high, 'b' = medium, 'c' = low)
	/// </summary>
	[JsonPropertyName("priority")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Priority { get; set; }

	/// <summary>
	/// Optional: User ID to assign the card to
	/// </summary>
	[JsonPropertyName("assigneeId")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? AssigneeId { get; set; }

	/// <summary>
	/// Optional: Due date in ISO 8601 format (e.g., "2024-12-31T23:59:59Z")
	/// </summary>
	[JsonPropertyName("dueDate")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? DueDate { get; set; }

	/// <summary>
	/// Optional: Move card to a different deck
	/// </summary>
	[JsonPropertyName("deckId")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? DeckId { get; set; }

	/// <summary>
	/// Optional: Assign card to a milestone
	/// </summary>
	[JsonPropertyName("milestoneId")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? MilestoneId { get; set; }

	/// <summary>
	/// Optional: Assign card to a sprint
	/// </summary>
	[JsonPropertyName("sprintId")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? SprintId { get; set; }

	/// <summary>
	/// Optional: Card visibility ("normal" or "archived" for soft delete)
	/// </summary>
	[JsonPropertyName("visibility")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Visibility { get; set; }

	/// <summary>
	/// Optional: Card status
	/// </summary>
	[JsonPropertyName("status")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Status { get; set; }

	/// <summary>
	/// Optional: the card's tags as projectTag ids (from tag_list). Replaces the card's master tags.
	/// </summary>
	[JsonPropertyName("masterTags")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string[]? MasterTags { get; set; }

	/// <summary>
	/// Optional: convert the card type. true makes it a Doc (reference material, status-less);
	/// false converts it back to a work card. Omit to leave the card type unchanged.
	/// </summary>
	[JsonPropertyName("isDoc")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public bool? IsDoc { get; set; }

	/// <summary>
	/// US 777: control flag (not a card field). When true, removes the card from its run by sending an
	/// explicit <c>sprintId: null</c> — the one way to clear the relation, since an omitted/empty
	/// <see cref="SprintId"/> reads as "leave unchanged". Mutually exclusive with <see cref="SprintId"/>.
	/// </summary>
	[JsonIgnore]
	public bool? ClearSprint { get; set; }

	/// <summary>
	/// US 778: control flag (not a card field). When true, removes the card's milestone by sending an
	/// explicit <c>milestoneId: null</c>, the one way to clear it (an omitted/empty <see cref="MilestoneId"/>
	/// reads as "leave unchanged"). Mutually exclusive with <see cref="MilestoneId"/>.
	/// </summary>
	[JsonIgnore]
	public bool? ClearMilestone { get; set; }

	/// <summary>
	/// US 778: control flag (not a card field). When true, clears the card's due date by sending an
	/// explicit <c>dueDate: null</c>, the one way to clear it (an omitted/empty <see cref="DueDate"/>
	/// reads as "leave unchanged"). Mutually exclusive with <see cref="DueDate"/>.
	/// </summary>
	[JsonIgnore]
	public bool? ClearDueDate { get; set; }

	/// <summary>
	/// US 778: control flag (not a card field). When true, unassigns the card by sending an explicit
	/// <c>assigneeId: null</c>, the one way to clear it (an omitted/empty <see cref="AssigneeId"/>
	/// reads as "leave unchanged"). Mutually exclusive with <see cref="AssigneeId"/>.
	/// </summary>
	[JsonIgnore]
	public bool? ClearAssignee { get; set; }
}
