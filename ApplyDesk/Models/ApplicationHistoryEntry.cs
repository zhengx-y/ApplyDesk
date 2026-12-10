using System;

namespace ApplyDesk.Models
{
    public sealed class ApplicationHistoryEntry
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public Guid CompanyId { get; init; }
        public string CompanyName { get; init; } = string.Empty;
        public DateTimeOffset SubmittedAt { get; init; }
    }
}
