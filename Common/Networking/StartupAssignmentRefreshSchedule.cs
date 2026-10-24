namespace customskin.Common.Networking
{
	public static class StartupAssignmentRefreshSchedule
	{
		public const int IntervalTicks = 5 * 60;
		public const int DurationTicks = 60 * 60;
		public const int RequestCount = DurationTicks / IntervalTicks;

		public static bool IsRefreshDue(int elapsedTicks)
			=> elapsedTicks > 0 && elapsedTicks <= DurationTicks && elapsedTicks % IntervalTicks == 0;
	}
}
