namespace Page_switching;

public readonly record struct WaveTransferChunk(int Segment, int Axis, int Point, int Offset, int Count,
    int SegmentCount, long Completed, bool EndOfSegment);

// 逻辑段与实际 ADS 小批次分开，保证最后一批不跨段、不串轴。
public static class WaveTransferChunks
{
    private const int POINTS_PER_SEGMENT = 100000;
    private const int POINTS_PER_WRITE = 1024;
    private const int AXIS_COUNT = 4;

    public static IEnumerable<WaveTransferChunk> Create(int count)
    {
        if (count is < 4 or > WaveTrajectoryFile.MaximumPoints)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        long completed = 0;
        for (int offset = 0; offset < count; offset += POINTS_PER_SEGMENT)
        {
            int segment_count = Math.Min(POINTS_PER_SEGMENT, count - offset);
            for (int axis_number = 1; axis_number <= AXIS_COUNT; axis_number++)
            {
                for (int point_in_segment = 0;
                    point_in_segment < segment_count;
                    point_in_segment += POINTS_PER_WRITE)
                {
                    int write_count = Math.Min(
                        POINTS_PER_WRITE,
                        segment_count - point_in_segment);
                    completed += write_count;
                    bool is_end_of_segment = axis_number == AXIS_COUNT
                        && point_in_segment + write_count == segment_count;
                    yield return new(
                        offset / POINTS_PER_SEGMENT,
                        axis_number,
                        point_in_segment,
                        offset + point_in_segment,
                        write_count,
                        segment_count,
                        completed,
                        is_end_of_segment);
                }
            }
        }
    }
}
