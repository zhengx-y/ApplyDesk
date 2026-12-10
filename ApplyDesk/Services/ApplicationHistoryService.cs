using System;
using System.Collections.Generic;
using System.Linq;
using ApplyDesk.Models;

namespace ApplyDesk.Services
{
    public sealed class ApplicationHistoryService
    {
        private readonly FileService _files;
        public ApplicationHistoryService(FileService files) => _files = files;

        public IReadOnlyList<ApplicationHistoryEntry> Load() => _files.LoadApplicationHistory();

        public static IReadOnlyList<DailyApplicationHistory> GroupByDay(IEnumerable<ApplicationHistoryEntry> entries) =>
            entries.GroupBy(e => DateOnly.FromDateTime(e.SubmittedAt.DateTime))
                .OrderByDescending(g => g.Key)
                .Select(g => new DailyApplicationHistory(g.Key, g.OrderByDescending(e => e.SubmittedAt).ToArray()))
                .ToArray();

        public static ApplicationHistoryStatistics Calculate(IEnumerable<ApplicationHistoryEntry> entries, DateOnly today)
        {
            var days = GroupByDay(entries);
            var best = days.OrderByDescending(d => d.Entries.Count).ThenBy(d => d.Date).FirstOrDefault();
            return new ApplicationHistoryStatistics(days.FirstOrDefault(d => d.Date == today)?.Entries.Count ?? 0,
                days.Sum(d => d.Entries.Count), best?.Entries.Count ?? 0, best?.Date);
        }
    }

    public sealed record DailyApplicationHistory(DateOnly Date, IReadOnlyList<ApplicationHistoryEntry> Entries);
    public sealed record ApplicationHistoryStatistics(int Today, int AllTime, int BestDayCount, DateOnly? BestDayDate);
}
