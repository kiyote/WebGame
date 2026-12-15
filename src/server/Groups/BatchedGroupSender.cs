using Microsoft.AspNetCore.SignalR;
using WebGame.Server.Hubs;

namespace WebGame.Server.Groups;

internal sealed class BatchedGroupSender : BackgroundService {
	private readonly BatchedGroup _group;
	private readonly IHubContext<AppHub> _hub;
	private readonly TimeProvider _timeProvider;
	private readonly TimeSpan _flushInterval;

	public BatchedGroupSender(
		BatchedGroup group,
		IHubContext<AppHub> hub,
		TimeProvider timeProvider,
		TimeSpan flushInterval
	) {
		_group = group;
		_hub = hub;
		_timeProvider = timeProvider;
		_flushInterval = flushInterval;
	}

	protected override async Task ExecuteAsync( CancellationToken stoppingToken ) {
		try {
			using PeriodicTimer timer = new PeriodicTimer( _flushInterval, _timeProvider );
			Task<bool> nextTick = timer.WaitForNextTickAsync( stoppingToken ).AsTask();
			List<BatchedGroupItem> batch = [];
			while( !stoppingToken.IsCancellationRequested ) {
				await Task.WhenAny( nextTick, _group.WaitUntilFullAsync() );
				stoppingToken.ThrowIfCancellationRequested();
				if( nextTick.IsCompleted ) {
					_ = await nextTick;
					nextTick = timer.WaitForNextTickAsync( stoppingToken ).AsTask();
				}

				batch = _group.Swap( batch );
				if( batch.Count > 0 ) {
					await _hub.Clients.Group( _group.Name ).SendAsync( "GroupBatch", new GroupBatch( batch ), stoppingToken );
					batch.Clear();
				}
			}
		} finally {
			_group.Stop();
		}
	}

	private sealed record GroupBatch( IReadOnlyList<BatchedGroupItem> Items );
}
