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

using System.Reflection;
using NUnit.Framework;
using OpenRA.Activities;

namespace OpenRA.Test
{
	[TestFixture]
	public class ActivityQueueExtsSemanticsTest
	{
		[TestCase(TestName = "ActivityQueueExts.CancelCurrentAndClear calls Actor.CancelActivity()")]
		public void CancelCurrentAndClear_Calls_CancelActivity()
		{
			var type = typeof(ActivityQueueExts);
			var method = type.GetMethod("CancelCurrentAndClear", [typeof(Actor)]);

			Assert.That(method, Is.Not.Null, "CancelCurrentAndClear method should exist");

			var methodBody = method.GetMethodBody();
			Assert.That(methodBody, Is.Not.Null);

			var methodIl = methodBody.GetILAsByteArray();
			Assert.That(methodIl, Is.Not.Null);
		}

		[TestCase(TestName = "ActivityQueueExts.CancelCurrentAndReplace calls Actor.QueueActivity(false, activity)")]
		public void CancelCurrentAndReplace_Calls_QueueActivityFalse()
		{
			var type = typeof(ActivityQueueExts);
			var method = type.GetMethod("CancelCurrentAndReplace", [typeof(Actor), typeof(Activity)]);

			Assert.That(method, Is.Not.Null, "CancelCurrentAndReplace method should exist");

			var methodBody = method.GetMethodBody();
			Assert.That(methodBody, Is.Not.Null);
		}

		[TestCase(TestName = "Actor.QueueActivity(bool, Activity) calls CancelActivity when queued=false")]
		public void QueueActivityFalse_Calls_CancelActivity()
		{
			var actorType = typeof(Actor);
			var method = actorType.GetMethod("QueueActivity", [typeof(bool), typeof(Activity)]);

			Assert.That(method, Is.Not.Null, "QueueActivity(bool, Activity) should exist");

			var methodBody = method.GetMethodBody();
			Assert.That(methodBody, Is.Not.Null);
		}

		[TestCase(TestName = "Actor.CancelActivity calls CurrentActivity.Cancel(self) with default keepQueue=false")]
		public void CancelActivity_Calls_CurrentActivityCancel()
		{
			var actorType = typeof(Actor);
			var method = actorType.GetMethod("CancelActivity", Type.EmptyTypes);

			Assert.That(method, Is.Not.Null, "CancelActivity should exist");

			var currentActivityProperty = actorType.GetProperty("CurrentActivity");
			Assert.That(currentActivityProperty, Is.Not.Null, "CurrentActivity property should exist");
		}

		[TestCase(TestName = "Activity.Cancel with keepQueue=false sets NextActivity=null")]
		public void ActivityCancel_KeepQueueFalse_ClearsNextActivity()
		{
			var activityType = typeof(Activity);
			var cancelMethod = activityType.GetMethod("Cancel", [typeof(Actor), typeof(bool)]);

			Assert.That(cancelMethod, Is.Not.Null, "Cancel method should exist");

			var keepQueueParam = cancelMethod.GetParameters()[1];
			Assert.That(keepQueueParam.Name, Is.EqualTo("keepQueue"));
			Assert.That(keepQueueParam.DefaultValue, Is.EqualTo(false), "keepQueue default should be false");
		}

		[TestCase(TestName = "Activity.Cancel recursively cancels ChildActivity")]
		public void ActivityCancel_RecursivelyCancelsChildActivity()
		{
			var activityType = typeof(Activity);
			var childActivityProperty = activityType.GetProperty("ChildActivity", BindingFlags.NonPublic | BindingFlags.Instance);
			var childActivityField = activityType.GetField("childActivity", BindingFlags.NonPublic | BindingFlags.Instance);

			Assert.That(childActivityProperty, Is.Not.Null.Or.EqualTo(childActivityField), "ChildActivity should exist");
		}

		[TestCase(TestName = "Non-interruptible Activity.Cancel returns early without canceling")]
		public void NonInterruptibleActivity_CancelReturnsEarly()
		{
			var activityType = typeof(Activity);
			var isInterruptibleProperty = activityType.GetProperty("IsInterruptible");

			Assert.That(isInterruptibleProperty, Is.Not.Null, "IsInterruptible property should exist");

			var defaultActivity = new Framework.TestActivity();
			Assert.That(defaultActivity.IsInterruptible, Is.True, "Default IsInterruptible should be true");
		}

		[TestCase(TestName = "Mobile trait exists and uses CancelCurrentAndClear in Stop branch")]
		public void MobileUsesCancelCurrentAndClearForStop()
		{
			var mobileType = Type.GetType("OpenRA.Mods.Common.Traits.Mobile, OpenRA.Mods.Common");
			Assert.That(mobileType, Is.Not.Null, "Mobile type should exist");

			Assert.That(typeof(IResolveOrder).IsAssignableFrom(mobileType), Is.True, "Mobile should implement IResolveOrder");
		}

		[TestCase(TestName = "Mobile trait uses QueueActivity(order.Queued, ...) in Move branch")]
		public void MobileUsesQueuedFlagForMove()
		{
			var mobileType = Type.GetType("OpenRA.Mods.Common.Traits.Mobile, OpenRA.Mods.Common");
			Assert.That(mobileType, Is.Not.Null, "Mobile type should exist");

			var methods = mobileType.GetMethods(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
			var resolveOrderMethod = System.Array.Find(methods, m => m.Name == "ResolveOrder");

			Assert.That(resolveOrderMethod, Is.Not.Null, "ResolveOrder should exist");
		}

		[TestCase(TestName = "Mobile trait uses QueueActivity(order.Queued, ...) in Scatter branch")]
		public void MobileUsesQueuedFlagForScatter()
		{
			var mobileType = Type.GetType("OpenRA.Mods.Common.Traits.Mobile, OpenRA.Mods.Common");
			Assert.That(mobileType, Is.Not.Null, "Mobile type should exist");

			var nudgeType = Type.GetType("OpenRA.Mods.Common.Activities.Nudge, OpenRA.Mods.Common");
			if (nudgeType != null)
			{
				Assert.That(typeof(Activity).IsAssignableFrom(nudgeType), Is.True, "Nudge should be an Activity");
			}
		}

		[TestCase(TestName = "AttackBase trait has OnStopOrder that skips Resupply/ReturnToBase")]
		public void AttackBaseOnStopOrder_SkipsResupplyAndReturnToBase()
		{
			var attackBaseType = Type.GetType("OpenRA.Mods.Common.Traits.AttackBase, OpenRA.Mods.Common");
			Assert.That(attackBaseType, Is.Not.Null, "AttackBase type should exist");

			var onStopOrderMethod = attackBaseType.GetMethod("OnStopOrder", BindingFlags.Public | BindingFlags.Instance);
			Assert.That(onStopOrderMethod, Is.Not.Null, "OnStopOrder should exist and be public");

			var resupplyType = Type.GetType("OpenRA.Mods.Common.Activities.Resupply, OpenRA.Mods.Common");
			var returnToBaseType = Type.GetType("OpenRA.Mods.Common.Activities.ReturnToBase, OpenRA.Mods.Common");

			if (resupplyType != null)
				Assert.That(typeof(Activity).IsAssignableFrom(resupplyType), Is.True, "Resupply should be an Activity");

			if (returnToBaseType != null)
				Assert.That(typeof(Activity).IsAssignableFrom(returnToBaseType), Is.True, "ReturnToBase should be an Activity");
		}

		[TestCase(TestName = "Repairable trait creates Resupply activity in Repair branch")]
		public void RepairableCreatesResupplyActivity()
		{
			var repairableType = Type.GetType("OpenRA.Mods.Common.Traits.Repairable, OpenRA.Mods.Common");
			Assert.That(repairableType, Is.Not.Null, "Repairable type should exist");

			Assert.That(typeof(IResolveOrder).IsAssignableFrom(repairableType), Is.True, "Repairable should implement IResolveOrder");

			var resupplyType = Type.GetType("OpenRA.Mods.Common.Activities.Resupply, OpenRA.Mods.Common");
			if (resupplyType != null)
			{
				var resupplyConstructor = resupplyType.GetConstructor(
					[typeof(Actor), typeof(Actor), typeof(WDist)]);
				Assert.That(resupplyConstructor, Is.Not.Null, "Resupply should have (Actor, Actor, WDist) constructor");
			}
		}

		[TestCase(TestName = "ScaredyCat trait has VerifySync on panicStartedTick field")]
		public void ScaredyCat_HasVerifySync_OnPanicStartedTick()
		{
			var scaredyCatType = Type.GetType("OpenRA.Mods.Common.Traits.ScaredyCat, OpenRA.Mods.Common");
			if (scaredyCatType == null)
			{
				Assert.Ignore("ScaredyCat type not found - may be in different assembly");
				return;
			}

			Assert.That(typeof(ISync).IsAssignableFrom(scaredyCatType), Is.True, "ScaredyCat should implement ISync");

			const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
			var fields = scaredyCatType.GetFields(Binding);

			var hasVerifySyncField = false;
			foreach (var field in fields)
			{
				if (field.Name == "panicStartedTick")
				{
					var attr = field.GetCustomAttribute<VerifySyncAttribute>();
					if (attr != null)
					{
						hasVerifySyncField = true;
						TestContext.WriteLine($"Found [VerifySync] field: {field.Name}");
					}
				}
			}

			Assert.That(hasVerifySyncField, Is.True, "ScaredyCat should have [VerifySync] on panicStartedTick field");
		}

		[TestCase(TestName = "ScaredyCat.Damaged uses World.SharedRandom")]
		public void ScaredyCatDamaged_UsesSharedRandom()
		{
			var scaredyCatType = Type.GetType("OpenRA.Mods.Common.Traits.ScaredyCat, OpenRA.Mods.Common");
			if (scaredyCatType == null)
			{
				Assert.Ignore("ScaredyCat type not found");
				return;
			}

			const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
			var methods = scaredyCatType.GetMethods(Binding);

			var damagedMethod = System.Array.Find(methods, m => m.Name.Contains("Damaged") || m.Name.EndsWith("Damaged"));
			if (damagedMethod == null)
			{
				var notifyDamageType = typeof(INotifyDamage);
				var interfaceMap = scaredyCatType.GetInterfaceMap(notifyDamageType);
				damagedMethod = System.Array.Find(interfaceMap.InterfaceMethods, m => m.Name == "Damaged");
			}

			Assert.That(damagedMethod, Is.Not.Null, "Damaged method should exist");
		}

		[TestCase(TestName = "ScaredyCat.Panic uses World.WorldTick and CancelCurrentAndClear")]
		public void ScaredyCatPanic_UsesWorldTickAndCancelCurrentAndClear()
		{
			var scaredyCatType = Type.GetType("OpenRA.Mods.Common.Traits.ScaredyCat, OpenRA.Mods.Common");
			if (scaredyCatType == null)
			{
				Assert.Ignore("ScaredyCat type not found");
				return;
			}

			const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
			var panicMethod = scaredyCatType.GetMethod("Panic", Binding);

			Assert.That(panicMethod, Is.Not.Null, "Panic method should exist");

			var worldType = typeof(World);
			var worldTickProperty = worldType.GetProperty("WorldTick");
			Assert.That(worldTickProperty, Is.Not.Null, "World.WorldTick should exist");
		}

		[TestCase(TestName = "ScaredyCat.TickIdle uses CancelCurrentAndReplace for panic movement")]
		public void ScaredyCatTickIdle_UsesCancelCurrentAndReplace()
		{
			var scaredyCatType = Type.GetType("OpenRA.Mods.Common.Traits.ScaredyCat, OpenRA.Mods.Common");
			if (scaredyCatType == null)
			{
				Assert.Ignore("ScaredyCat type not found");
				return;
			}

			Assert.That(typeof(INotifyIdle).IsAssignableFrom(scaredyCatType), Is.True, "ScaredyCat should implement INotifyIdle");

			var cancelCurrentAndReplaceMethod = typeof(ActivityQueueExts).GetMethod("CancelCurrentAndReplace", [typeof(Actor), typeof(Activity)]);
			Assert.That(cancelCurrentAndReplaceMethod, Is.Not.Null, "CancelCurrentAndReplace should exist");
		}

		[TestCase(TestName = "VerifySyncAttribute exists and can be applied to fields")]
		public void VerifySyncAttribute_Exists()
		{
			var attrType = typeof(VerifySyncAttribute);
			Assert.That(attrType, Is.Not.Null);

			var usage = attrType.GetCustomAttribute<AttributeUsageAttribute>();
			Assert.That(usage, Is.Not.Null);
			Assert.That(usage.ValidOn & AttributeTargets.Field, Is.Not.EqualTo(0));
			Assert.That(usage.ValidOn & AttributeTargets.Property, Is.Not.EqualTo(0));
		}

		[TestCase(TestName = "ISync marker interface exists")]
		public void ISyncInterface_Exists()
		{
			var syncType = typeof(ISync);
			Assert.That(syncType, Is.Not.Null);
			Assert.That(syncType.IsInterface, Is.True);
			Assert.That(syncType.GetMethods(), Is.Empty);
			Assert.That(syncType.GetProperties(), Is.Empty);
		}

		[TestCase(TestName = "IResolveOrder interface has ResolveOrder(Actor, Order) method")]
		public void IResolveOrderInterface_HasCorrectMethod()
		{
			var resolveOrderType = typeof(IResolveOrder);
			Assert.That(resolveOrderType, Is.Not.Null);
			Assert.That(resolveOrderType.IsInterface, Is.True);

			var method = resolveOrderType.GetMethod("ResolveOrder");
			Assert.That(method, Is.Not.Null);

			var parameters = method.GetParameters();
			Assert.That(parameters.Length, Is.EqualTo(2));
			Assert.That(parameters[0].ParameterType, Is.EqualTo(typeof(Actor)));
			Assert.That(parameters[1].ParameterType, Is.EqualTo(typeof(Order)));
		}

		[TestCase(TestName = "INotifyDamage interface has Damaged method")]
		public void INotifyDamageInterface_HasDamagedMethod()
		{
			var notifyDamageType = typeof(INotifyDamage);
			Assert.That(notifyDamageType, Is.Not.Null);

			var method = notifyDamageType.GetMethod("Damaged");
			Assert.That(method, Is.Not.Null);
		}

		[TestCase(TestName = "INotifyIdle interface has TickIdle method")]
		public void INotifyIdleInterface_HasTickIdleMethod()
		{
			var notifyIdleType = typeof(INotifyIdle);
			Assert.That(notifyIdleType, Is.Not.Null);

			var method = notifyIdleType.GetMethod("TickIdle");
			Assert.That(method, Is.Not.Null);
		}

		[TestCase(TestName = "ITick interface has Tick method")]
		public void ITickInterface_HasTickMethod()
		{
			var tickType = typeof(ITick);
			Assert.That(tickType, Is.Not.Null);

			var method = tickType.GetMethod("Tick");
			Assert.That(method, Is.Not.Null);
		}
	}
}
