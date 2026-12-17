using System.Runtime.CompilerServices;
using System.Text.Json;

namespace WebGame.Server.Scene;

internal sealed class SceneState : ISceneState {
	private readonly Lock _gate = new();
	private readonly Dictionary<string, Entry> _objects = [ with( StringComparer.Ordinal ) ];
	private TaskCompletionSource _changed = new( TaskCreationOptions.RunContinuationsAsynchronously );

	public void Set<T>( string id, string kind, T data ) {
		Set( id, kind, data, default );
	}

	public void Set<T>( string id, string kind, T data, SceneAudience audience ) {
		ArgumentException.ThrowIfNullOrWhiteSpace( id );
		ArgumentException.ThrowIfNullOrWhiteSpace( kind );
		SceneObject item = new( id, kind, JsonSerializer.SerializeToElement( data, JsonSerializerOptions.Web ) );
		lock( _gate ) {
			_objects[ id ] = new Entry( item, audience );
			SignalChange();
		}
	}

	public void Remove( string id ) {
		lock( _gate ) {
			if( _objects.Remove( id ) ) {
				SignalChange();
			}
		}
	}

	public void RemoveConnectionObjects( string connectionId ) {
		lock( _gate ) {
			bool removed = false;
			foreach( (string? id, Entry? entry) in _objects ) {
				if( entry.Audience.IsOnly( connectionId ) ) {
					removed |= _objects.Remove( id );
				}
			}
			if( removed ) {
				SignalChange();
			}
		}
	}

	public async IAsyncEnumerable<IReadOnlyList<SceneObject>> WatchAsync(
		string connectionId, [EnumeratorCancellation] CancellationToken cancellationToken
	) {
		TaskCompletionSource disconnected = new( TaskCreationOptions.RunContinuationsAsynchronously );
		using CancellationTokenRegistration registration = cancellationToken.Register( () => disconnected.TrySetResult() );
		SceneObject[]? previous = null;
		while( !cancellationToken.IsCancellationRequested ) {
			SceneObject[] snapshot;
			Task changed;
			lock( _gate ) {
				snapshot = [ .. _objects.Values.Where( entry => entry.Audience.Includes( connectionId ) ).Select( entry => entry.Object ) ];
				changed = _changed.Task;
			}
			if( previous is null || !previous.AsSpan().SequenceEqual( snapshot ) ) {
				previous = snapshot;
				yield return snapshot;
			}
			_ = await Task.WhenAny( changed, disconnected.Task );
		}
	}

	private void SignalChange() {
		_changed.SetResult();
		_changed = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
	}

	private sealed record Entry( SceneObject Object, SceneAudience Audience );
}

internal sealed record SceneObject( string Id, string Kind, JsonElement Data );
