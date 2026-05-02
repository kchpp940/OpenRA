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

using System.Collections.Generic;
using OpenRA.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Activities
{
	public class Retreat : Activity
	{
		readonly Actor safePoint;
		readonly IMove move;
		readonly Color targetLineColor;
		readonly WDist closeEnough;

		public Retreat(Actor self, Actor safePoint, WDist closeEnough, Color targetLineColor)
		{
			IsInterruptible = true;
			this.safePoint = safePoint;
			this.closeEnough = closeEnough;
			this.targetLineColor = targetLineColor;
			move = self.Trait<IMove>();
		}

		protected override void OnFirstRun(Actor self)
		{
			if (safePoint == null || !safePoint.IsInWorld || safePoint.IsDead)
			{
				Cancel(self);
				return;
			}

			QueueChild(move.MoveWithinRange(Target.FromActor(safePoint), closeEnough, targetLineColor: targetLineColor));
		}

		public override bool Tick(Actor self)
		{
			if (IsCanceling)
				return true;

			if (safePoint == null || !safePoint.IsInWorld || safePoint.IsDead)
				return true;

			return false;
		}

		public override void Cancel(Actor self, bool keepQueue = false)
		{
			base.Cancel(self, keepQueue);
		}

		public override IEnumerable<TargetLineNode> TargetLineNodes(Actor self)
		{
			if (safePoint != null && safePoint.IsInWorld && !safePoint.IsDead)
				yield return new TargetLineNode(Target.FromActor(safePoint), targetLineColor);

			if (ChildActivity != null)
				foreach (var n in ChildActivity.TargetLineNodes(self))
					yield return n;
		}
	}
}
