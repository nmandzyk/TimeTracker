namespace TimeTracker.Core.Reports;

public record TimeEntry(Guid Id, DateTime StartUtc, DateTime EndUtc, string Description);
