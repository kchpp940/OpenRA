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

namespace OpenRA.Activities
{
	public static class ActivityQueueExts
	{
		/// <summary>
		/// <para>Cancels the current activity and queues a new one to replace it.</para>
		/// <para>This is semantically equivalent to <c>QueueActivity(false, activity)</c>.</para>
		/// <para>Effects:</para>
		/// <list type="bullet">
		/// <item><term>Cancels CurrentActivity</term><description>with <c>keepQueue=false</c></description></item>
		/// <item><term>Clears NextActivity</term><description>chain is discarded</description></item>
		/// <item><term>Cancels ChildActivity</term><description>recursively</description></item>
		/// <item><term>Queues the new activity</term><description>as the new CurrentActivity</description></item>
		/// </list>
		/// <para>Use when: You want to interrupt whatever the actor is doing and start something new.</para>
		/// <para>Example scenarios: Auto-reaction to damage (ScaredyCat), collision response, forced actions.</para>
		/// </summary>
		/// <param name="self">The actor to modify.</param>
		/// <param name="activity">The new activity to queue after canceling.</param>
		public static void CancelCurrentAndReplace(this Actor self, Activity activity)
		{
			self.QueueActivity(false, activity);
		}

		/// <summary>
		/// <para>Cancels the current activity and clears all queued activities.</para>
		/// <para>This is semantically equivalent to <c>CancelActivity()</c>.</para>
		/// <para>Effects:</para>
		/// <list type="bullet">
		/// <item><term>Cancels CurrentActivity</term><description>with <c>keepQueue=false</c></description></item>
		/// <item><term>Clears NextActivity</term><description>chain is discarded</description></item>
		/// <item><term>Cancels ChildActivity</term><description>recursively</description></item>
		/// </list>
		/// <para>Use when: You want to stop the actor entirely without replacing its activity.</para>
		/// <para>Example scenarios: Stop order, panic start, owner change.</para>
		/// </summary>
		/// <param name="self">The actor to modify.</param>
		public static void CancelCurrentAndClear(this Actor self)
		{
			self.CancelActivity();
		}
	}
}
