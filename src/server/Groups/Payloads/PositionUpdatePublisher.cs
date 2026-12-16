using System.Numerics;

namespace WebGame.Server.Groups.Payloads;

internal sealed class PositionUpdatePublisher : IPositionUpdatePublisher {
	public ValueTask EnqueueAsync(
		BatchedGroup group,
		int objectId,
		long tick,
		float heading,
		Vector2 position,
		Vector2 velocity,
		CancellationToken cancellationToken = default
	) {
		ArgumentNullException.ThrowIfNull( group );
		PositionUpdate payload = new PositionUpdate(
			objectId, heading, new WireVector2( position.X, position.Y ), new WireVector2( velocity.X, velocity.Y ) );
		return group.EnqueueAsync( "PositionUpdate", objectId, tick, payload, cancellationToken );
	}

	private sealed record PositionUpdate( int ObjectId, float Heading, WireVector2 Position, WireVector2 Velocity );

	private readonly record struct WireVector2( float X, float Y );
}
