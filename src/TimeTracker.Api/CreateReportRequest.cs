namespace TimeTracker.Api;

public record CreateReportRequest(DateTimeOffset? StartUtc, DateTimeOffset? EndUtc, string? Description);
