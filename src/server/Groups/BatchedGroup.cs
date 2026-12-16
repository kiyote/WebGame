namespace WebGame.Server.Groups;

internal sealed class BatchedGroup {
	private readonly Lock _gate = new Lock();
	private List<BatchedGroupItem> _receiving = [];
	private readonly Dictionary<(string Type, int ObjectId), int> _receivingIndices = [];
	private TaskCompletionSource _spaceAvailable = new( TaskCreationOptions.RunContinuationsAsynchronously );
	private int _inFlightCount;
	private int _highWaterCount;
	private bool _stopped;

	public BatchedGroup( string name, int maxBatchCount ) {
		Name = name;
		MaxBatchCount = maxBatchCount;
	}

	public string Name { get; }
	private int MaxBatchCount { get; }

	public async ValueTask EnqueueAsync(
		string type, int objectId, long tick, object? payload, CancellationToken cancellationToken = default
	) {
		ArgumentException.ThrowIfNullOrWhiteSpace( type );
		while( true ) {
			Task spaceAvailable;
			lock( _gate ) {
				cancellationToken.ThrowIfCancellationRequested();
				if( _stopped ) {
					throw new InvalidOperationException( $"Batching has stopped for group '{Name}'." );
				}

				(string Type, int ObjectId) key = (type, objectId);
				if( _receivingIndices.TryGetValue( key, out int index ) ) {
					BatchedGroupItem current = _receiving[index];
					if( tick >= current.Tick ) {
						_receiving[index] = new BatchedGroupItem( type, tick, payload );
					}
					RecordHighWaterCount();
					return;
				}

				if( _receiving.Count < MaxBatchCount ) {
					_receivingIndices.Add( key, _receiving.Count );
					_receiving.Add( new BatchedGroupItem( type, tick, payload ) );
					RecordHighWaterCount();
					return;
				}
				spaceAvailable = _spaceAvailable.Task;
			}
			await spaceAvailable.WaitAsync( cancellationToken );
		}
	}

	internal List<BatchedGroupItem> Swap( List<BatchedGroupItem> spare ) {
		lock( _gate ) {
			if( _receiving.Count == 0 ) {
				return spare;
			}

			if( _receiving.Count == MaxBatchCount ) {
				_spaceAvailable.SetResult();
				_spaceAvailable = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
			}
			List<BatchedGroupItem> batch = _receiving;
			_receiving = spare;
			_receivingIndices.Clear();
			_inFlightCount = batch.Count;
			RecordHighWaterCount();
			return batch;
		}
	}

	internal int ReadAndResetHighWaterCount() {
		lock( _gate ) {
			int highWaterCount = _highWaterCount;
			_highWaterCount = _receiving.Count + _inFlightCount;
			return highWaterCount;
		}
	}

	internal void CompleteSend() {
		lock( _gate ) {
			_inFlightCount = 0;
		}
	}

	internal void Stop() {
		lock( _gate ) {
			_stopped = true;
			_receiving.Clear();
			_receivingIndices.Clear();
			_inFlightCount = 0;
			_spaceAvailable.TrySetResult();
		}
	}

	private void RecordHighWaterCount() {
		_highWaterCount = Math.Max( _highWaterCount, _receiving.Count + _inFlightCount );
	}
}

internal sealed record BatchedGroupItem( string Type, long Tick, object? Payload );
