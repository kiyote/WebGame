using System.ComponentModel.DataAnnotations;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.SignalR;
using WebGame.Server.Scene;
using WebGame.Server.Scene.Chat;
using WebGame.Server.Scene.Players;

namespace WebGame.Server.Hubs;

internal sealed class AppHub : Hub {

	private static readonly object _sceneWatchKey = new();
	private readonly ILogger<AppHub> _logger;
	private readonly ISceneState _scene;
	private readonly IPlayerManager _players;
	private readonly IClientChatHandler _clientChat;

	public AppHub(
		ILogger<AppHub> logger,
		ISceneState scene,
		IPlayerManager players,
		IClientChatHandler clientChat
	) {
		_logger = logger;
		_scene = scene;
		_players = players;
		_clientChat = clientChat;
	}

	public bool Ping( int? averagePingMs ) {
		if( averagePingMs is < 0 or > 60_000 ) {
			throw new HubException( "Reported ping must be between 0 and 60000 ms." );
		}
		if( Context.ConnectionAborted.IsCancellationRequested ) {
			return false;
		}
		if( averagePingMs is int pingMs ) {
			_players.SetPing( Context.ConnectionId, pingMs );
		}
		return true;
	}

	public void SendChatMessage( string message ) {
		try {
			_clientChat.SendChatMessage( message, GetUserName() );
		} catch( ValidationException exception ) {
			throw new HubException( exception.Message, exception );
		}
	}

	public IAsyncEnumerable<IReadOnlyList<SceneObject>> WatchScene( CancellationToken cancellationToken ) {
		IDictionary<object, object?> items = Context.Items;
		lock( items ) {
			if( !items.TryAdd( _sceneWatchKey, true ) ) {
				throw new HubException( "This connection already started a scene stream." );
			}
		}
		string connectionId = Context.ConnectionId;
		return LogSceneStreamFailuresAsync( _scene.WatchAsync( connectionId, cancellationToken ), connectionId, cancellationToken );
	}

	private async IAsyncEnumerable<IReadOnlyList<SceneObject>> LogSceneStreamFailuresAsync(
		IAsyncEnumerable<IReadOnlyList<SceneObject>> stream,
		string connectionId,
		[EnumeratorCancellation] CancellationToken cancellationToken
	) {
		IAsyncEnumerator<IReadOnlyList<SceneObject>> enumerator;
		try {
			enumerator = stream.GetAsyncEnumerator( cancellationToken );
		} catch( Exception exception ) when( exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested ) {
			_logger.HubOperationFailed( LogLevel.Critical, nameof( WatchScene ), connectionId, exception );
			throw;
		}

		try {
			while( true ) {
				IReadOnlyList<SceneObject> snapshot;
				try {
					if( !await enumerator.MoveNextAsync() ) {
						yield break;
					}
					snapshot = enumerator.Current;
				} catch( Exception exception ) when( exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested ) {
					_logger.HubOperationFailed( LogLevel.Critical, nameof( WatchScene ), connectionId, exception );
					throw;
				}
				yield return snapshot;
			}
		} finally {
			await DisposeSceneStreamAsync( enumerator, connectionId, cancellationToken );
		}
	}

	private async ValueTask DisposeSceneStreamAsync(
		IAsyncEnumerator<IReadOnlyList<SceneObject>> enumerator, string connectionId, CancellationToken cancellationToken
	) {
		try {
			await enumerator.DisposeAsync();
		} catch( Exception exception ) when( exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested ) {
			_logger.HubOperationFailed( LogLevel.Critical, nameof( WatchScene ), connectionId, exception );
			throw;
		}
	}

	public override async Task OnConnectedAsync() {
		string userName = GetUserName();
		_logger.ClientConnected( Context.ConnectionId, userName );
		_players.Connect( Context.ConnectionId, userName );
		await base.OnConnectedAsync();
	}

	public override async Task OnDisconnectedAsync( Exception? exception ) {
		string userName = GetUserName();
		_logger.ClientDisconnected( Context.ConnectionId, userName );
		_scene.RemoveConnectionObjects( Context.ConnectionId );
		_players.Disconnect( Context.ConnectionId );
		await base.OnDisconnectedAsync( exception );
	}

	private string GetUserName() {
		string? userName = Context.User?.Identity?.Name ?? Context.UserIdentifier;
		if( string.IsNullOrWhiteSpace( userName ) ) {
			throw new InvalidOperationException( "An authenticated hub connection must include a name or user ID." );
		}
		return userName;
	}
}
