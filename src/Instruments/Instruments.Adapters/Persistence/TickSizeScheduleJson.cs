using System.Text.Json;
using Instruments.Entities;

namespace Instruments.Adapters.Persistence;

public static class TickSizeScheduleJson
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public static string Write(TickSizeSchedule schedule) =>
        JsonSerializer.Serialize(new StoredTickSizeSchedule(schedule.BaseTickSize, [.. schedule.Steps]), SerializerOptions);

    public static TickSizeSchedule Read(string json)
    {
        var stored = JsonSerializer.Deserialize<StoredTickSizeSchedule>(json, SerializerOptions)
            ?? throw new InvalidOperationException("Tick size schedule cannot be read.");
        return new TickSizeSchedule(stored.BaseTickSize, stored.Steps);
    }

    private sealed record StoredTickSizeSchedule(decimal BaseTickSize, TickSizeStep[] Steps);
}
