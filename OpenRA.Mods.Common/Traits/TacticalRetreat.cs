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

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using OpenRA.Activities;
using OpenRA.Mods.Common.Activities;
using OpenRA.Support;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.Traits
{
	[Desc("Enables tactical retreat behavior when health is low.")]
	public class TacticalRetreatInfo : PausableConditionalTraitInfo, Requires<IHealthInfo>, Requires<IMoveInfo>, IObservesVariablesInfo
	{
		[Desc("Health percentage threshold (0-100) below which retreat is triggered.")]
		public readonly int RetreatThreshold = 25;

		[Desc("Health percentage threshold (0-100) above which retreat mode ends if already triggered.")]
		public readonly int RetreatEndThreshold = 75;

		[Desc("Search radius (in cells) for safe points.")]
		public readonly WDist SearchRadius = WDist.FromCells(20);

		[Desc("Consider repair buildings defined in Repairable trait as safe points.")]
		public readonly bool UseRepairPoints = true;

		[Desc("Consider rearm buildings defined in Rearmable trait as safe points.")]
		public readonly bool UseRearmPoints = true;

		[Desc("Consider allied base buildings as safe points.")]
		public readonly bool UseBasePoints = true;

		[Desc("Actors that are considered safe points.")]
		[ActorReference]
		public readonly FrozenSet<string> SafePointActors = FrozenSet<string>.Empty;

		[Desc("Duration (in ticks) that attack orders are blocked after retreat starts.")]
		public readonly int AttackBlockDuration = 125;

		[Desc("Duration (in ticks) of the cooldown after retreat before it can trigger again.")]
		public readonly int RetreatCooldown = 250;

		[Desc("Chance (out of 100) that retreat will trigger when conditions are met.")]
		public readonly int RetreatChance = 100;

		[GrantedConditionReference]
		[Desc("Condition to grant when retreating.")]
		public readonly string RetreatCondition = null;

		[Desc("Voice to play when retreating.")]
		[VoiceReference]
		public readonly string Voice = "Action";

		[Desc("Color to use for the target line when retreating.")]
		public readonly Color TargetLineColor = Color.Yellow;

		public override object Create(ActorInitializer init) { return new TacticalRetreat(init.Self, this); }
	}

	public class TacticalRetreat : PausableConditionalTrait<TacticalRetreatInfo>,
		INotifyDamage, INotifyDamageStateChanged, ITick, ISync,
		IIssueOrder, IResolveOrder, IOrderVoice, IObservesVariables
	{
		readonly Actor self;
		readonly IHealth health;
		readonly Repairable repairable;
		readonly RepairableNear repairableNear;
		readonly Rearmable rearmable;
		readonly IMove move;

		[VerifySync]
		int retreatStartedTick;

		[VerifySync]
		int attackBlockEndTick;

		[VerifySync]
		int cooldownEndTick;

		int conditionToken = Actor.InvalidConditionToken;

		bool IsRetreating => retreatStartedTick > 0;
		bool IsAttackBlocked => self.World.WorldTick < attackBlockEndTick;
		bool IsOnCooldown => self.World.WorldTick < cooldownEndTick;

		public TacticalRetreat(Actor self, TacticalRetreatInfo info)
			: base(info)
		{
			this.self = self;
			health = self.Trait<IHealth>();
			repairable = self.TraitOrDefault<Repairable>();
			repairableNear = self.TraitOrDefault<RepairableNear>();
			rearmable = self.TraitOrDefault<Rearmable>();
			move = self.Trait<IMove>();
		}

		void ITick.Tick(Actor self)
		{
			if (IsTraitDisabled || IsTraitPaused)
				return;

			if (IsRetreating)
			{
				if (health.HP * 100L >= health.MaxHP * Info.RetreatEndThreshold)
				{
					EndRetreat();
					return;
				}

				if (self.CurrentActivity == null || !HasRetreatActivity())
				{
					var safePoint = FindNearestSafePoint();
					if (safePoint == null)
					{
						EndRetreat();
						return;
					}

					if (self.CurrentActivity != null && !(self.CurrentActivity is Retreat))
						self.CancelActivity();

					QueueRetreatActivity(safePoint);
				}
			}
		}

		bool HasRetreatActivity()
		{
			if (self.CurrentActivity == null)
				return false;

			return self.CurrentActivity.ActivitiesImplementing<Retreat>(true).Any();
		}

		void INotifyDamage.Damaged(Actor self, AttackInfo e)
		{
			if (IsTraitDisabled || IsTraitPaused)
				return;

			if (e.Damage.Value <= 0)
				return;

			CheckRetreatConditions();
		}

		void INotifyDamageStateChanged.DamageStateChanged(Actor self, AttackInfo e)
		{
			if (IsTraitDisabled || IsTraitPaused)
				return;

			CheckRetreatConditions();
		}

		void CheckRetreatConditions()
		{
			if (IsRetreating || IsOnCooldown)
				return;

			if (health.HP * 100L > health.MaxHP * Info.RetreatThreshold)
				return;

			if (self.World.SharedRandom.Next(100) >= Info.RetreatChance)
				return;

			var safePoint = FindNearestSafePoint();
			if (safePoint == null)
				return;

			StartRetreat(safePoint);
		}

		Actor FindNearestSafePoint()
		{
			var candidates = new List<(Actor Actor, int Priority)>();

			if (Info.UseRepairPoints)
			{
				var repairActors = new HashSet<string>();
				if (repairable != null)
					foreach (var a in repairable.Info.RepairActors)
						repairActors.Add(a);
				if (repairableNear != null)
					foreach (var a in repairableNear.Info.RepairActors)
						repairActors.Add(a);

				if (repairActors.Count > 0)
				{
					var repairBuildings = self.World.ActorsWithTrait<RepairsUnits>()
						.Where(a => !a.Actor.IsDead && a.Actor.IsInWorld
							&& a.Actor.Owner.IsAlliedWith(self.Owner)
							&& repairActors.Contains(a.Actor.Info.Name)
							&& (self.CenterPosition - a.Actor.CenterPosition).HorizontalLengthSquared <= Info.SearchRadius.LengthSquared);

					foreach (var b in repairBuildings)
						candidates.Add((b.Actor, 0));
				}
			}

			if (Info.UseRearmPoints && rearmable != null)
			{
				var rearmActors = rearmable.Info.RearmActors;
				if (rearmActors.Count > 0)
				{
					var rearmBuildings = self.World.Actors
						.Where(a => !a.IsDead && a.IsInWorld
							&& a.Owner.IsAlliedWith(self.Owner)
							&& rearmActors.Contains(a.Info.Name)
							&& (self.CenterPosition - a.CenterPosition).HorizontalLengthSquared <= Info.SearchRadius.LengthSquared);

					foreach (var b in rearmBuildings)
						candidates.Add((b, 1));
				}
			}

			if (Info.SafePointActors.Count > 0)
			{
				var safeActors = self.World.Actors
					.Where(a => !a.IsDead && a.IsInWorld
						&& a.Owner.IsAlliedWith(self.Owner)
						&& Info.SafePointActors.Contains(a.Info.Name)
						&& (self.CenterPosition - a.CenterPosition).HorizontalLengthSquared <= Info.SearchRadius.LengthSquared);

				foreach (var a in safeActors)
					candidates.Add((a, 1));
			}

			if (Info.UseBasePoints)
			{
				var baseBuildings = self.World.ActorsWithTrait<BaseBuilding>()
					.Where(a => !a.Actor.IsDead && a.Actor.IsInWorld
						&& a.Actor.Owner == self.Owner
						&& (self.CenterPosition - a.Actor.CenterPosition).HorizontalLengthSquared <= Info.SearchRadius.LengthSquared);

				foreach (var b in baseBuildings)
					candidates.Add((b.Actor, 2));
			}

			if (candidates.Count == 0)
				return null;

			return candidates
				.OrderBy(c => c.Priority)
				.ThenBy(c => (self.Location - c.Actor.Location).LengthSquared)
				.FirstOrDefault().Actor;
		}

		void StartRetreat(Actor safePoint)
		{
			if (safePoint == null)
				return;

			retreatStartedTick = self.World.WorldTick;
			attackBlockEndTick = self.World.WorldTick + Info.AttackBlockDuration;

			if (!string.IsNullOrEmpty(Info.RetreatCondition) && conditionToken == Actor.InvalidConditionToken)
				conditionToken = self.GrantCondition(Info.RetreatCondition);

			var voiced = self.TraitOrDefault<IVoiced>();
			if (voiced != null && !string.IsNullOrEmpty(Info.Voice))
				voiced.PlayVoice(self, Info.Voice);

			if (self.CurrentActivity != null)
				self.CancelActivity();

			QueueRetreatActivity(safePoint);
		}

		void QueueRetreatActivity(Actor safePoint)
		{
			if (safePoint == null || !safePoint.IsInWorld || safePoint.IsDead)
				return;

			WDist closeEnough = WDist.FromCells(4);
			if (repairableNear != null)
				closeEnough = repairableNear.Info.CloseEnough;

			var retreatActivity = new Retreat(self, safePoint, closeEnough, Info.TargetLineColor);
			self.QueueActivity(false, retreatActivity);
			self.ShowTargetLines();
		}

		void EndRetreat()
		{
			if (!IsRetreating)
				return;

			retreatStartedTick = 0;
			cooldownEndTick = self.World.WorldTick + Info.RetreatCooldown;

			if (conditionToken != Actor.InvalidConditionToken)
				conditionToken = self.RevokeCondition(conditionToken);
		}

		IEnumerable<IOrderTargeter> IIssueOrder.Orders
		{
			get
			{
				if (IsTraitDisabled)
					yield break;

				yield return new TacticalRetreatOrderTargeter(this);
			}
		}

		Order IIssueOrder.IssueOrder(Actor self, IOrderTargeter order, in Target target, bool queued)
		{
			if (order is TacticalRetreatOrderTargeter)
				return new Order("TacticalRetreat", self, target, queued);

			return null;
		}

		void IResolveOrder.ResolveOrder(Actor self, Order order)
		{
			if (IsTraitDisabled)
				return;

			if (order.OrderString == "TacticalRetreat")
			{
				if (!order.Target.IsValidFor(self))
					return;

				if (order.Target.Type == TargetType.Actor)
				{
					var targetActor = order.Target.Actor;
					if (targetActor.IsDead || !targetActor.IsInWorld)
						return;

					if (targetActor.Owner.IsAlliedWith(self.Owner))
					{
						StartRetreat(targetActor);
						self.ShowTargetLines();
					}
				}

				return;
			}

			if (IsRetreating)
			{
				var isAttackOrder = order.OrderString == "Attack" ||
					order.OrderString == "ForceAttack" ||
					order.OrderString == "AttackMove" ||
					order.OrderString == "AssaultMove";

				if (isAttackOrder && IsAttackBlocked)
					return;

				EndRetreat();
			}
		}

		string IOrderVoice.VoicePhraseForOrder(Actor self, Order order)
		{
			if (IsTraitDisabled)
				return null;

			if (order.OrderString == "TacticalRetreat")
				return Info.Voice;

			return null;
		}

		public override IEnumerable<VariableObserver> GetVariableObservers()
		{
			foreach (var observer in base.GetVariableObservers())
				yield return observer;
		}

		sealed class TacticalRetreatOrderTargeter : IOrderTargeter
		{
			readonly TacticalRetreat tacticalRetreat;

			public TacticalRetreatOrderTargeter(TacticalRetreat tacticalRetreat)
			{
				this.tacticalRetreat = tacticalRetreat;
			}

			public string OrderID => "TacticalRetreat";
			public int OrderPriority => 5;
			public bool IsQueued { get; private set; }

			public bool CanTarget(Actor self, in Target target, ref TargetModifiers modifiers, ref string cursor)
			{
				if (target.Type != TargetType.Actor)
					return false;

				IsQueued = modifiers.HasModifier(TargetModifiers.ForceQueue);

				var targetActor = target.Actor;
				if (targetActor.IsDead || !targetActor.IsInWorld)
					return false;

				if (!targetActor.Owner.IsAlliedWith(self.Owner))
					return false;

				var info = tacticalRetreat.Info;
				var isRepairPoint = info.UseRepairPoints &&
					(targetActor.Info.HasTraitInfo<RepairsUnitsInfo>() ||
					(tacticalRetreat.repairable != null && tacticalRetreat.repairable.Info.RepairActors.Contains(targetActor.Info.Name)) ||
					(tacticalRetreat.repairableNear != null && tacticalRetreat.repairableNear.Info.RepairActors.Contains(targetActor.Info.Name)));

				var isRearmPoint = info.UseRearmPoints && tacticalRetreat.rearmable != null &&
					tacticalRetreat.rearmable.Info.RearmActors.Contains(targetActor.Info.Name);

				var isSafePoint = info.SafePointActors.Contains(targetActor.Info.Name);
				var isBasePoint = info.UseBasePoints && targetActor.Info.HasTraitInfo<BaseBuildingInfo>();

				return isRepairPoint || isRearmPoint || isSafePoint || isBasePoint;
			}

			public bool TargetOverridesSelection(Actor self, in Target target, List<Actor> actorsAt, CPos xy, TargetModifiers modifiers)
			{
				return modifiers.HasModifier(TargetModifiers.ForceMove);
			}
		}
	}
}
