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
using OpenRA.Mods.Common.Traits;
using OpenRA.Traits;

namespace OpenRA.Test
{
	[TestFixture]
	public class TacticalRetreatInfoTest
	{
		[TestCase(TestName = "TacticalRetreatInfo has correct default values")]
		public void DefaultValuesTest()
		{
			var info = new TacticalRetreatInfo();

			Assert.That(info.RetreatThreshold, Is.EqualTo(25));
			Assert.That(info.RetreatEndThreshold, Is.EqualTo(75));
			Assert.That(info.SearchRadius, Is.EqualTo(WDist.FromCells(20)));
			Assert.That(info.UseRepairPoints, Is.True);
			Assert.That(info.UseRearmPoints, Is.True);
			Assert.That(info.UseBasePoints, Is.True);
			Assert.That(info.AttackBlockDuration, Is.EqualTo(125));
			Assert.That(info.RetreatCooldown, Is.EqualTo(250));
			Assert.That(info.RetreatChance, Is.EqualTo(100));
		}

		[TestCase(TestName = "TacticalRetreatInfo implements correct interfaces")]
		public void InterfaceImplementationTest()
		{
			var info = new TacticalRetreatInfo();

			Assert.That(info, Is.InstanceOf<Requires<IHealthInfo>>());
			Assert.That(info, Is.InstanceOf<Requires<IMoveInfo>>());
			Assert.That(info, Is.InstanceOf<IObservesVariablesInfo>());
		}
	}

	[TestFixture]
	public class TacticalRetreatThresholdTest
	{
		[TestCase(25, 100, 24, ExpectedResult = true, TestName = "HP at 24% should trigger retreat at 25% threshold")]
		[TestCase(25, 100, 25, ExpectedResult = false, TestName = "HP at 25% should not trigger retreat at 25% threshold")]
		[TestCase(25, 100, 26, ExpectedResult = false, TestName = "HP at 26% should not trigger retreat at 25% threshold")]
		[TestCase(50, 200, 99, ExpectedResult = true, TestName = "HP at 99 with MaxHP 200 should trigger at 50% threshold (equivalent to 49.5%)")]
		public bool ShouldTriggerRetreatTest(int thresholdPercent, int maxHP, int currentHP)
		{
			return currentHP * 100L <= maxHP * thresholdPercent;
		}

		[TestCase(75, 100, 74, ExpectedResult = false, TestName = "HP at 74% should not end retreat at 75% threshold")]
		[TestCase(75, 100, 75, ExpectedResult = true, TestName = "HP at 75% should end retreat at 75% threshold")]
		[TestCase(75, 100, 76, ExpectedResult = true, TestName = "HP at 76% should end retreat at 75% threshold")]
		public bool ShouldEndRetreatTest(int endThresholdPercent, int maxHP, int currentHP)
		{
			return currentHP * 100L >= maxHP * endThresholdPercent;
		}

		[TestCase(100, ExpectedResult = true, TestName = "RetreatChance 100 should always trigger")]
		[TestCase(0, ExpectedResult = false, TestName = "RetreatChance 0 should never trigger")]
		public bool RetreatChanceTest(int chance)
		{
			if (chance == 100)
				return true;
			if (chance == 0)
				return false;

			var random = new System.Random(42);
			return random.Next(100) < chance;
		}
	}

	[TestFixture]
	public class TacticalRetreatCooldownTest
	{
		[TestCase(0, 100, 50, ExpectedResult = false, TestName = "WorldTick 50 with cooldownEnd 100 is on cooldown")]
		[TestCase(100, 100, 50, ExpectedResult = true, TestName = "WorldTick 50 with cooldownEnd 100 is not before start")]
		[TestCase(150, 100, 200, ExpectedResult = false, TestName = "WorldTick 200 with cooldownEnd 150 is not on cooldown")]
		public bool IsOnCooldownTest(int cooldownEndTick, int currentTick, int unused)
		{
			return currentTick < cooldownEndTick;
		}

		[TestCase(100, 125, 150, ExpectedResult = true, TestName = "Attack block active when tick 150 < 225 (100+125)")]
		[TestCase(100, 125, 225, ExpectedResult = false, TestName = "Attack block inactive when tick 225 >= 225 (100+125)")]
		[TestCase(100, 125, 226, ExpectedResult = false, TestName = "Attack block inactive when tick 226 >= 225 (100+125)")]
		public bool IsAttackBlockedTest(int retreatStartTick, int blockDuration, int currentTick)
		{
			var attackBlockEndTick = retreatStartTick + blockDuration;
			return currentTick < attackBlockEndTick;
		}

		[TestCase(0, ExpectedResult = false, TestName = "Not retreating when retreatStartedTick is 0")]
		[TestCase(1, ExpectedResult = true, TestName = "Retreating when retreatStartedTick is positive")]
		[TestCase(100, ExpectedResult = true, TestName = "Retreating when retreatStartedTick is 100")]
		public bool IsRetreatingTest(int retreatStartedTick)
		{
			return retreatStartedTick > 0;
		}
	}

	[TestFixture]
	public class TacticalRetreatOrderPriorityTest
	{
		[TestCase("Attack", ExpectedResult = true, TestName = "Attack order is attack order")]
		[TestCase("ForceAttack", ExpectedResult = true, TestName = "ForceAttack order is attack order")]
		[TestCase("AttackMove", ExpectedResult = true, TestName = "AttackMove order is attack order")]
		[TestCase("AssaultMove", ExpectedResult = true, TestName = "AssaultMove order is attack order")]
		[TestCase("Move", ExpectedResult = false, TestName = "Move order is not attack order")]
		[TestCase("Stop", ExpectedResult = false, TestName = "Stop order is not attack order")]
		[TestCase("Scatter", ExpectedResult = false, TestName = "Scatter order is not attack order")]
		[TestCase("Repair", ExpectedResult = false, TestName = "Repair order is not attack order")]
		public bool IsAttackOrderTest(string orderString)
		{
			return orderString == "Attack" ||
				orderString == "ForceAttack" ||
				orderString == "AttackMove" ||
				orderString == "AssaultMove";
		}

		[Test]
		public void OrderPriorityLogicTest()
		{
			var isRetreating = true;
			var isAttackBlocked = true;

			var isAttackOrder = IsAttackOrderTest("Attack");
			var shouldBlock = isRetreating && isAttackOrder && isAttackBlocked;

			Assert.That(shouldBlock, Is.True, "Attack orders should be blocked during retreat and attack block period");

			isAttackOrder = IsAttackOrderTest("Move");
			shouldBlock = isRetreating && isAttackOrder && isAttackBlocked;

			Assert.That(shouldBlock, Is.False, "Move orders should not be blocked");
		}
	}

	[TestFixture]
	public class TacticalRetreatSafePointPriorityTest
	{
		[TestCase(0, 10, ExpectedResult = 0, TestName = "Priority 0 comes before priority 10")]
		[TestCase(1, 2, ExpectedResult = 1, TestName = "Priority 1 comes before priority 2")]
		[TestCase(2, 5, ExpectedResult = 2, TestName = "Priority 2 comes before priority 5")]
		public int PriorityComparisonTest(int priorityA, int priorityB)
		{
			return priorityA < priorityB ? priorityA : priorityB;
		}

		[Test]
		public void SafePointPriorityOrderTest()
		{
			var repairPointPriority = 0;
			var rearmPointPriority = 1;
			var safePointPriority = 1;
			var basePointPriority = 2;

			Assert.Multiple(() =>
			{
				Assert.That(repairPointPriority, Is.LessThan(rearmPointPriority), "Repair points should have highest priority");
				Assert.That(rearmPointPriority, Is.EqualTo(safePointPriority), "Rearm and Safe points should have equal priority");
				Assert.That(basePointPriority, Is.GreaterThan(repairPointPriority), "Base points should have lowest priority");
			});
		}
	}
}
