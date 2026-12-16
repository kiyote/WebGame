using WebGame.Server.Groups;

namespace WebGame.Server.Tests.Groups;

public sealed class AdaptiveFlushIntervalTests {
	[Test]
	public void SustainedHighWater_DoublesIntervalUpToEightTimesMinimum() {
		AdaptiveFlushInterval interval = new AdaptiveFlushInterval( TimeSpan.FromMilliseconds( 100 ), maxBatchCount: 100 );

		interval.Observe( 75 );
		interval.Observe( 75 );
		Assert.That( interval.CurrentInterval, Is.EqualTo( TimeSpan.FromMilliseconds( 100 ) ) );

		interval.Observe( 75 );
		Assert.That( interval.CurrentInterval, Is.EqualTo( TimeSpan.FromMilliseconds( 200 ) ) );
		for( int i = 0; i < 6; i++ ) {
			interval.Observe( 75 );
		}

		Assert.That( interval.CurrentInterval, Is.EqualTo( TimeSpan.FromMilliseconds( 800 ) ) );
	}

	[Test]
	public void SustainedLowWater_HalvesIntervalBackToMinimum() {
		AdaptiveFlushInterval interval = new AdaptiveFlushInterval( TimeSpan.FromMilliseconds( 100 ), maxBatchCount: 100 );
		for( int i = 0; i < 3; i++ ) {
			interval.Observe( 75 );
		}

		for( int i = 0; i < 4; i++ ) {
			interval.Observe( 25 );
		}
		Assert.That( interval.CurrentInterval, Is.EqualTo( TimeSpan.FromMilliseconds( 200 ) ) );

		interval.Observe( 25 );
		Assert.That( interval.CurrentInterval, Is.EqualTo( TimeSpan.FromMilliseconds( 100 ) ) );
	}
}
