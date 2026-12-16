namespace WebGame.Server.Groups;

internal sealed class AdaptiveFlushInterval {
	private const int HighWaterSamplesRequired = 3;
	private const int LowWaterSamplesRequired = 5;
	private static readonly TimeSpan MaximumTimerInterval = TimeSpan.FromMilliseconds( uint.MaxValue - 1 );

	private readonly TimeSpan _minimumInterval;
	private readonly TimeSpan _maximumInterval;
	private readonly int _highWaterMark;
	private readonly int _lowWaterMark;
	private int _highWaterSamples;
	private int _lowWaterSamples;

	public AdaptiveFlushInterval( TimeSpan minimumInterval, int maxBatchCount ) {
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero( minimumInterval.Ticks );
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero( maxBatchCount );
		_minimumInterval = minimumInterval;
		_maximumInterval = TimeSpan.FromTicks( Math.Min( minimumInterval.Ticks * 8, MaximumTimerInterval.Ticks ) );
		_highWaterMark = Math.Max( 1, (int)( ( maxBatchCount * 3L + 3 ) / 4 ) );
		_lowWaterMark = maxBatchCount / 4;
		CurrentInterval = minimumInterval;
	}

	public TimeSpan CurrentInterval { get; private set; }

	public void Observe( int highWaterCount ) {
		if( highWaterCount >= _highWaterMark ) {
			_highWaterSamples++;
			_lowWaterSamples = 0;
			if( _highWaterSamples >= HighWaterSamplesRequired ) {
				CurrentInterval = TimeSpan.FromTicks( Math.Min( CurrentInterval.Ticks * 2, _maximumInterval.Ticks ) );
				_highWaterSamples = 0;
			}
			return;
		}

		if( highWaterCount <= _lowWaterMark ) {
			_lowWaterSamples++;
			_highWaterSamples = 0;
			if( _lowWaterSamples >= LowWaterSamplesRequired ) {
				CurrentInterval = TimeSpan.FromTicks( Math.Max( CurrentInterval.Ticks / 2, _minimumInterval.Ticks ) );
				_lowWaterSamples = 0;
			}
			return;
		}

		_highWaterSamples = 0;
		_lowWaterSamples = 0;
	}
}
