using Microsoft.AspNetCore.SignalR;
using WebGame.Server.Hubs;

namespace WebGame.Server.Groups;

internal sealed class BatchedGroupSender : BackgroundService {
	private readonly BatchedGroup _group;
	private readonly IHubContext<AppHub> _hub;
	private readonly TimeProvider _timeProvider;
	private readonly AdaptiveFlushInterval _flushInterval;

	public BatchedGroupSender(
		BatchedGroup group,
		IHubContext<AppHub> hub,
		TimeProvider timeProvider,
		TimeSpan flushInterval,
		int maxBatchCount
	) {
		_group = group;
		_hub = hub;
		_timeProvider = timeProvider;
		_flushInterval = new AdaptiveFlushInterval( flushInterval, maxBatchCount );
	}

	protected override async Task ExecuteAsync( CancellationToken stoppingToken ) {
		try {
			List<BatchedGroupItem> batch = [];
			while( !stoppingToken.IsCancellationRequested ) {
				_flushInterval.Observe( _group.ReadAndResetHighWaterCount() );
				await Task.Delay( _flushInterval.CurrentInterval, _timeProvider, stoppingToken );
				stoppingToken.ThrowIfCancellationRequested();
				batch = _group.Swap( batch );
				if( batch.Count > 0 ) {
					try {
						await _hub.Clients.Group( _group.Name ).SendAsync( "GroupBatch", new GroupBatch( batch ), stoppingToken );
					} finally {
						_group.CompleteSend();
						batch.Clear();
					}
				}
			}
		} finally {
			_group.Stop();
		}
	}

	private sealed record GroupBatch( IReadOnlyList<BatchedGroupItem> Items );
}
