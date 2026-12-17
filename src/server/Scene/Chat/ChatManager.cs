using WebGame.Server.Services.Chat;

namespace WebGame.Server.Scene.Chat;

internal sealed class ChatManager : IChatManager {
	private const string SceneId = "chat";
	private const int HistoryLimit = 200;
	private readonly Lock _gate = new();
	private readonly List<ChatMessage> _history = [];
	private readonly ISceneState _scene;
	private readonly IChatMessageProcessor _chatMessageProcessor;

	public ChatManager( ISceneState scene, IChatMessageProcessor chatMessageProcessor ) {
		_scene = scene;
		_chatMessageProcessor = chatMessageProcessor;
	}

	public Guid Add( string message, string userName ) {
		return AddEntry( message, userName, ChatMessageSeverity.Normal );
	}

	public Guid Add( string message ) {
		return Add( message, ChatMessageSeverity.Normal );
	}

	public Guid Add( string message, ChatMessageSeverity severity ) {
		return AddEntry( message, null, severity );
	}

	public void Update( Guid id, string message ) {
		lock( _gate ) {
			int index = FindIndex( id );
			ChatMessage entry = _history[ index ];
			_history[ index ] = entry with { Message = PrepareMessage( message, entry.Sender ) };
			PublishHistory();
		}
	}

	public void Remove( Guid id ) {
		lock( _gate ) {
			_history.RemoveAt( FindIndex( id ) );
			PublishHistory();
		}
	}

	private Guid AddEntry( string message, string? sender, ChatMessageSeverity severity ) {
		string severityName = severity switch {
			ChatMessageSeverity.Normal => "normal",
			ChatMessageSeverity.Important => "important",
			_ => throw new ArgumentOutOfRangeException( nameof( severity ), severity, "Unsupported chat message severity." )
		};
		ChatMessage entry = new( Guid.NewGuid(), sender, PrepareMessage( message, sender ), severityName );
		lock( _gate ) {
			if( _history.Count == HistoryLimit ) {
				_history.RemoveAt( 0 );
			}
			_history.Add( entry );
			PublishHistory();
		}
		return entry.Id;
	}

	private string PrepareMessage( string message, string? sender ) {
		ArgumentException.ThrowIfNullOrWhiteSpace( message );
		return sender is null ? message : _chatMessageProcessor.Process( message );
	}

	private int FindIndex( Guid id ) {
		int index = _history.FindIndex( entry => entry.Id == id );
		return index >= 0 ? index : throw new KeyNotFoundException( $"Chat message '{id}' is not in the current history." );
	}

	private void PublishHistory() {
		if( _history.Count == 0 ) {
			_scene.Remove( SceneId );
		} else {
			_scene.Set( SceneId, "chat", _history );
		}
	}

	private sealed record ChatMessage( Guid Id, string? Sender, string Message, string Severity );
}
