using LibationUiBase.ProcessQueue;
using System.Collections.Specialized;

namespace LibationUiBase.Tests;

[TestClass]
[DoNotParallelize]
public class ProcessBookQueueTests : QueueTestBase
{
	[TestMethod]
	public void a_list_that_only_follows_the_events_matches_the_queue_after_every_change()
	{
		ProcessBookViewModel a = Book("A"), b = Book("B"), c = Book("C"), d = Book("D"), e = Book("E");
		var queue = new ProcessBookQueue(new TrackedQueue<LiberationJob>());
		var bound = new List<ProcessBookViewModel>();
		queue.CollectionChanged += (_, change) => Apply(change, bound);

		Step(() => queue.Enqueue([a, b, c, d, e]));
		Step(() => queue.MoveQueuePosition(e, QueuePosition.First));
		Step(() => queue.MoveQueuePosition(a, QueuePosition.Last));
		CollectionAssert.AreEqual(new[] { e, b, c, d, a }, bound);

		Step(() => queue.TryDequeueNext(out _));
		Step(() => queue.TryDequeueNext(out _));
		Step(() => queue.MarkCompleted(b));
		Step(() => queue.MarkCompleted(e));
		CollectionAssert.AreEqual(new[] { b, e, c, d, a }, bound);

		Step(() => queue.RemoveQueued(d));
		Step(() => queue.RemoveCompleted(b));
		Step(queue.ClearCompleted);
		CollectionAssert.AreEqual(new[] { c, a }, bound);
		Step(queue.ClearQueue);
		Assert.IsEmpty(bound);

		void Step(Action change)
		{
			change();
			CollectionAssert.AreEqual(queue.ToList(), bound);
		}
	}

	private static void Apply(NotifyCollectionChangedEventArgs change, List<ProcessBookViewModel> bound)
	{
		switch (change.Action)
		{
			case NotifyCollectionChangedAction.Add:
				bound.InsertRange(change.NewStartingIndex, change.NewItems!.Cast<ProcessBookViewModel>());
				break;
			case NotifyCollectionChangedAction.Remove:
				CollectionAssert.AreEqual(change.OldItems, bound.GetRange(change.OldStartingIndex, change.OldItems!.Count));
				bound.RemoveRange(change.OldStartingIndex, change.OldItems.Count);
				break;
			case NotifyCollectionChangedAction.Move:
				Assert.AreSame(change.NewItems![0], bound[change.OldStartingIndex]);
				bound.RemoveAt(change.OldStartingIndex);
				bound.Insert(change.NewStartingIndex, (ProcessBookViewModel)change.NewItems[0]!);
				break;
			default:
				Assert.Fail($"Unexpected {change.Action}");
				break;
		}
	}
}
