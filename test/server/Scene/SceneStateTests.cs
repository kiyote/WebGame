using WebGame.Server.Scene;

namespace WebGame.Server.Tests.Scene;

public sealed class SceneStateTests {
	[Test]
	public async Task WatchAsync_CompletesWhenDisconnectedWhileWaitingForAChange() {
		SceneState scene = new();
		using CancellationTokenSource disconnect = new();
		await using IAsyncEnumerator<IReadOnlyList<SceneObject>> watch =
			scene.WatchAsync( "client", disconnect.Token ).GetAsyncEnumerator();

		Assert.That( await watch.MoveNextAsync(), Is.True );
		Task<bool> next = watch.MoveNextAsync().AsTask();
		Assert.That( next.IsCompleted, Is.False );

		await disconnect.CancelAsync();

		Assert.That( await next.WaitAsync( TimeSpan.FromSeconds( 5 ) ), Is.False );
	}
}
