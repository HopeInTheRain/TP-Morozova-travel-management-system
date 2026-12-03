namespace TripService.Data;

public sealed class TripDocument
{
    public int Id { get; set; }
    public int TripId { get; set; }
    public string Title { get; set; } = "";
    public string DocumentType { get; set; } = "";
    public string FileName { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public DateTime CreatedUtc { get; set; }
}

public sealed class TripImpression
{
    public int Id { get; set; }
    public int TripId { get; set; }
    public string Comment { get; set; } = "";
    public string? PhotoFileName { get; set; }
    public byte[]? Photo { get; set; }
    public DateTime CreatedUtc { get; set; }
}
