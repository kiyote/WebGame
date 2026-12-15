namespace WebGame.Server.Groups;

internal sealed class BatchedGroup {
	private readonly Lock _gate = new Lock();
	private List<BatchedGroupItem> _receiving = [];
	private TaskCompletionSource _full = new( TaskCreationOptions.RunContinuationsAsynchronously );
	private TaskCompletionSource _spaceAvailable = new( TaskCreationOptions.RunContinuationsAsynchronously );
	private bool _stopped;

	public BatchedGroup( string name, int maxBatchCount ) {
		Name = name;
		MaxBatchCount = maxBatchCount;
	}

	public string Name { get; }
	private int MaxBatchCount { get; }

	public async ValueTask EnqueueAsync( string type, object? payload, CancellationToken cancellationToken = default ) {
		ArgumentException.ThrowIfNullOrWhiteSpace( type );
		while( true ) {
			Task spaceAvailable;
			lock( _gate ) {
				cancellationToken.ThrowIfCancellationRequested();
				if( _stopped ) {
					throw new InvalidOperationException( $"Batching has stopped for group '{Name}'." );
				}
				if( _receiving.Count < MaxBatchCount ) {
					_receiving.Add( new BatchedGroupItem( type, payload ) );
					if( _receiving.Count == MaxBatchCount ) {
						_full.SetResult();
					}
					return;
				}
				spaceAvailable = _spaceAvailable.Task;
			}
			await spaceAvailable.WaitAsync( cancellationToken );
		}
	}

	internal Task WaitUntilFullAsync() {
		lock( _gate ) {
			return _full.Task;
		}
	}

	internal List<BatchedGroupItem> Swap( List<BatchedGroupItem> spare ) {
		lock( _gate ) {
			if( _receiving.Count == 0 ) {
				return spare;
			}

			if( _receiving.Count == MaxBatchCount ) {
				_full = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
				_spaceAvailable.SetResult();
				_spaceAvailable = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
			}
			List<BatchedGroupItem> batch = _receiving;
			_receiving = spare;
			return batch;
		}
	}

	internal void Stop() {
		lock( _gate ) {
			_stopped = true;
			_receiving.Clear();
			_spaceAvailable.TrySetResult();
		}
	}
}

internal sealed record BatchedGroupItem( string Type, object? Payload );
