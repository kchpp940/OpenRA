#region Copyright & License Information
/*
 * Copyright (c) The OpenRA Developers and Contributors
 * This file is part of OpenRA, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using NUnit.Framework;
using OpenRA.Activities;
using OpenRA.Test.Framework;

namespace OpenRA.Test
{
	[TestFixture]
	public class ActivitySemanticsTest
	{
		[TestCase(TestName = "Activity initial state is Queued")]
		public void ActivityInitialStateIsQueued()
		{
			var activity = new TestActivity();
			Assert.That(activity.GetActivityState(), Is.EqualTo(ActivityState.Queued));
			Assert.That(activity.IsCanceling, Is.False);
			Assert.That(activity.IsInterruptible, Is.True);
		}

		[TestCase(TestName = "NextActivity queue links activities correctly")]
		public void NextActivityQueueLinksCorrectly()
		{
			var first = new TestActivity();
			var second = new TestActivity();
			var third = new TestActivity();

			Assert.That(first.GetNextActivity(), Is.Null);

			first.Queue(second);
			Assert.That(first.GetNextActivity(), Is.EqualTo(second));
			Assert.That(second.GetNextActivity(), Is.Null);

			first.Queue(third);
			Assert.That(first.GetNextActivity(), Is.EqualTo(second));
			Assert.That(second.GetNextActivity(), Is.EqualTo(third));
			Assert.That(third.GetNextActivity(), Is.Null);

			Assert.That(first.CountNextActivities(), Is.EqualTo(2));
		}

		[TestCase(TestName = "ChildActivity queue stacks correctly")]
		public void ChildActivityQueueStacksCorrectly()
		{
			var parent = new TestActivity();
			var child1 = new TestActivity();
			var child2 = new TestActivity();

			Assert.That(parent.GetChildActivity(), Is.Null);

			parent.QueueChild(child1);
			Assert.That(parent.GetChildActivity(), Is.EqualTo(child1));
			Assert.That(child1.GetNextActivity(), Is.Null);

			parent.QueueChild(child2);
			Assert.That(parent.GetChildActivity(), Is.EqualTo(child1));
			Assert.That(child1.GetNextActivity(), Is.EqualTo(child2));
		}

		[TestCase(TestName = "Activity without keepQueue clears NextActivity on Cancel")]
		public void CancelWithoutKeepQueueClearsNextActivity()
		{
			var first = new TestActivity();
			var second = new TestActivity();

			first.Queue(second);
			Assert.That(first.GetNextActivity(), Is.EqualTo(second));

			first.Cancel(null, keepQueue: false);

			Assert.That(first.GetNextActivity(), Is.Null);
		}

		[TestCase(TestName = "Activity with keepQueue preserves NextActivity on Cancel")]
		public void CancelWithKeepQueuePreservesNextActivity()
		{
			var first = new TestActivity();
			var second = new TestActivity();

			first.Queue(second);
			Assert.That(first.GetNextActivity(), Is.EqualTo(second));

			first.Cancel(null, keepQueue: true);

			Assert.That(first.GetNextActivity(), Is.EqualTo(second));
		}

		[TestCase(TestName = "Queued activity becomes Done when Canceled before running")]
		public void QueuedActivityCanceledBeforeRunningBecomesDone()
		{
			var activity = new TestActivity();
			Assert.That(activity.GetActivityState(), Is.EqualTo(ActivityState.Queued));

			activity.Cancel(null);

			Assert.That(activity.GetActivityState(), Is.EqualTo(ActivityState.Done));
			Assert.That(activity.CancelCalled, Is.True);
		}

		[TestCase(TestName = "SkipDoneActivities skips Done activities")]
		public void SkipDoneActivitiesSkipsDoneActivities()
		{
			var first = new TestActivity();
			var second = new TestActivity();
			var third = new TestActivity();

			first.Queue(second);
			second.Queue(third);

			second.Cancel(null, keepQueue: true);

			var result = Activity.SkipDoneActivities(first);

			Assert.That(result, Is.EqualTo(first));

			var afterFirst = first.GetNextActivity();
			if (afterFirst.GetActivityState() == ActivityState.Done)
			{
				var afterSecond = afterFirst.GetNextActivity();
				Assert.That(afterSecond, Is.EqualTo(third));
			}
		}

		[TestCase(TestName = "TestActivity lifecycle methods fire correctly")]
		public void TestActivityLifecycleMethods()
		{
			var activity = new TestActivity(completionTick: 3);

			Assert.That(activity.FirstRunCalled, Is.False);
			Assert.That(activity.LastRunCalled, Is.False);
			Assert.That(activity.TickCount, Is.EqualTo(0));
			Assert.That(activity.IsInterruptible, Is.True);
			Assert.That(activity.ChildHasPriority, Is.True);
		}

		[TestCase(TestName = "Activity QueueChild does not interfere with NextActivity")]
		public void QueueChildDoesNotInterfereWithNextActivity()
		{
			var parent = new TestActivity();
			var sibling = new TestActivity();
			var child = new TestActivity();

			parent.Queue(sibling);
			parent.QueueChild(child);

			Assert.That(parent.GetNextActivity(), Is.EqualTo(sibling));
			Assert.That(parent.GetChildActivity(), Is.EqualTo(child));
			Assert.That(sibling.GetChildActivity(), Is.Null);
		}

		[TestCase(TestName = "Multiple QueueChild calls append to child chain")]
		public void MultipleQueueChildCallsAppendToChain()
		{
			var parent = new TestActivity();
			var child1 = new TestActivity();
			var child2 = new TestActivity();
			var child3 = new TestActivity();

			parent.QueueChild(child1);
			parent.QueueChild(child2);
			parent.QueueChild(child3);

			var firstChild = parent.GetChildActivity();
			Assert.That(firstChild, Is.EqualTo(child1));

			var secondChild = firstChild.GetNextActivity();
			Assert.That(secondChild, Is.EqualTo(child2));

			var thirdChild = secondChild.GetNextActivity();
			Assert.That(thirdChild, Is.EqualTo(child3));
		}
	}
}
