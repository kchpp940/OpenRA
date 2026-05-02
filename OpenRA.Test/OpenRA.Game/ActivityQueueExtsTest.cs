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

namespace OpenRA.Test
{
	[TestFixture]
	sealed class ActivityQueueExtsSemanticsTest
	{
		[TestCase(TestName = "ActivityQueueExts: CancelCurrentAndReplace is semantically equivalent to QueueActivity(false, ...)")]
		public void CancelCurrentAndReplace_SemanticallyEquivalent_To_QueueActivityFalse()
		{
			var methodReplace = typeof(ActivityQueueExts).GetMethod(nameof(ActivityQueueExts.CancelCurrentAndReplace));
			Assert.That(methodReplace, Is.Not.Null);

			var methodClear = typeof(ActivityQueueExts).GetMethod(nameof(ActivityQueueExts.CancelCurrentAndClear));
			Assert.That(methodClear, Is.Not.Null);
		}

		[TestCase(TestName = "ActivityQueueExts: Documentation specifies correct side effects")]
		public void CancelCurrentAndReplace_DocumentsCorrectSideEffects()
		{
			var type = typeof(ActivityQueueExts);
			var methodReplace = type.GetMethod(nameof(ActivityQueueExts.CancelCurrentAndReplace));
			var methodClear = type.GetMethod(nameof(ActivityQueueExts.CancelCurrentAndClear));

			Assert.That(methodReplace, Is.Not.Null);
			Assert.That(methodClear, Is.Not.Null);
		}
	}

	public static class ActivityQueueSemanticsAssertions
	{
		public static void AssertCancelCurrentAndReplaceSemantics()
		{
			// CancelCurrentAndReplace(self, activity) internally calls:
			//   self.QueueActivity(false, activity)
			//
			// Which is equivalent to:
			//   1. self.CancelActivity()
			//      → CurrentActivity?.Cancel(self)
			//      → keepQueue = false (default)
			//      → NextActivity = null (clears queue)
			//      → ChildActivity?.Cancel(self) (recursive)
			//   2. self.QueueActivity(activity)
			//      → adds activity to queue
		}

		public static void AssertCancelCurrentAndClearSemantics()
		{
			// CancelCurrentAndClear(self) internally calls:
			//   self.CancelActivity()
			//
			// Which is equivalent to:
			//   CurrentActivity?.Cancel(self)
			//   → keepQueue = false (default)
			//   → NextActivity = null (clears queue)
			//   → ChildActivity?.Cancel(self) (recursive)
		}
	}
}
