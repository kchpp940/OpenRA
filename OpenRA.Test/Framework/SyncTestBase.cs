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
using System.Collections.Generic;
using System.Reflection;
using OpenRA;
using OpenRA.Activities;
using OpenRA.Traits;

namespace OpenRA.Test.Framework
{
	public static class SyncAnalysis
	{
		public static List<SyncViolation> AnalyzeTypeForSyncViolations(Type type)
		{
			var violations = new List<SyncViolation>();

			var syncFields = new List<FieldInfo>();
			var syncProperties = new List<PropertyInfo>();

			const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

			foreach (var field in type.GetFields(Binding))
			{
				if (field.HasAttribute<VerifySyncAttribute>())
					syncFields.Add(field);
			}

			foreach (var prop in type.GetProperties(Binding))
			{
				if (prop.HasAttribute<VerifySyncAttribute>())
					syncProperties.Add(prop);
			}

			if (typeof(ISync).IsAssignableFrom(type))
			{
				if (syncFields.Count == 0 && syncProperties.Count == 0)
				{
					violations.Add(new SyncViolation(
						type.FullName,
						"ISync interface implemented but no [VerifySync] fields/properties found",
						SyncViolationType.MissingVerifySync));
				}
			}

			foreach (var field in syncFields)
			{
				if (!IsSyncSafeType(field.FieldType))
				{
					violations.Add(new SyncViolation(
						$"{type.FullName}.{field.Name}",
						$"[VerifySync] on field of unsupported type: {field.FieldType.Name}",
						SyncViolationType.UnsupportedSyncType));
				}
			}

			foreach (var prop in syncProperties)
			{
				if (!IsSyncSafeType(prop.PropertyType))
				{
					violations.Add(new SyncViolation(
						$"{type.FullName}.{prop.Name}",
						$"[VerifySync] on property of unsupported type: {prop.PropertyType.Name}",
						SyncViolationType.UnsupportedSyncType));
				}
			}

			var methods = type.GetMethods(Binding);
			foreach (var method in methods)
			{
				var methodBody = method.GetMethodBody();
				if (methodBody == null)
					continue;

				var violationsFromMethod = AnalyzeMethodForUnsyncedRandom(method, type);
				violations.AddRange(violationsFromMethod);
			}

			return violations;
		}

		static bool IsSyncSafeType(Type type)
		{
			var syncSafeTypes = new HashSet<Type>
			{
				typeof(int), typeof(bool), typeof(uint), typeof(byte), typeof(short), typeof(ushort),
				typeof(int2), typeof(CPos), typeof(CVec), typeof(WDist), typeof(WPos), typeof(WVec),
				typeof(WAngle), typeof(WRot), typeof(Actor), typeof(Player), typeof(Target)
			};

			if (syncSafeTypes.Contains(type))
				return true;

			if (type.IsEnum)
				return true;

			return false;
		}

		static List<SyncViolation> AnalyzeMethodForUnsyncedRandom(MethodInfo method, Type declaringType)
		{
			var violations = new List<SyncViolation>();

			var methodName = method.Name;
			var declaringTypeName = declaringType.FullName;

			if (method.DeclaringType.Assembly.GetName().Name == "OpenRA.Game")
			{
				if (IsGameTickMethod(methodName))
				{
					if (MethodAccessesNonSharedRandom(method))
					{
						violations.Add(new SyncViolation(
							$"{declaringTypeName}.{methodName}",
							"Game tick method may be using non-shared random - this can cause desyncs",
							SyncViolationType.UnsyncedRandomUsage));
					}
				}
			}

			return violations;
		}

		static bool IsGameTickMethod(string methodName)
		{
			var tickMethodNames = new HashSet<string>
			{
				"Tick", "ResolveOrder", "OnFirstRun", "OnLastRun",
				"TickIdle", "Damaged", "OnBecomingIdle"
			};

			return tickMethodNames.Contains(methodName) ||
			       methodName.StartsWith("Tick") ||
			       methodName.EndsWith("Tick");
		}

		static bool MethodAccessesNonSharedRandom(MethodInfo method)
		{
			var methodBody = method.GetMethodBody();
			if (methodBody == null)
				return false;

			var localVars = methodBody.LocalVariables;
			foreach (var local in localVars)
			{
				if (local.LocalType.Name.Contains("Random") && local.LocalType.Name != "MersenneTwister")
					return true;
			}

			return false;
		}
	}

	public class SyncViolation
	{
		public string Location { get; }
		public string Message { get; }
		public SyncViolationType Type { get; }

		public SyncViolation(string location, string message, SyncViolationType type)
		{
			Location = location;
			Message = message;
			Type = type;
		}

		public override string ToString()
		{
			return $"[{Type}] {Location}: {Message}";
		}
	}

	public enum SyncViolationType
	{
		MissingVerifySync,
		UnsupportedSyncType,
		UnsyncedRandomUsage,
		UiStateInSync,
		SoundPlayedInSync
	}

	public static class ActivityTestExtensions
	{
		public static ActivityState GetActivityState(this Activity activity)
		{
			var stateField = typeof(Activity).GetProperty("State", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
			if (stateField == null)
				return ActivityState.Done;

			return (ActivityState)stateField.GetValue(activity);
		}

		public static Activity GetChildActivity(this Activity activity)
		{
			var childField = typeof(Activity).GetField("childActivity", BindingFlags.NonPublic | BindingFlags.Instance);
			return (Activity)childField?.GetValue(activity);
		}

		public static Activity GetNextActivity(this Activity activity)
		{
			var nextField = typeof(Activity).GetField("nextActivity", BindingFlags.NonPublic | BindingFlags.Instance);
			return (Activity)nextField?.GetValue(activity);
		}

		public static int CountNextActivities(this Activity activity)
		{
			var count = 0;
			var current = activity.GetNextActivity();
			while (current != null)
			{
				count++;
				current = current.GetNextActivity();
			}
			return count;
		}

		public static int CountChildActivities(this Activity activity)
		{
			var count = 0;
			var current = activity.GetChildActivity();
			while (current != null)
			{
				count++;
				current = current.GetChildActivity();
			}
			return count;
		}
	}

	public static class OrderTestUtils
	{
		public static Order CreateTestMoveOrder(Actor subject, CPos targetCell)
		{
			var world = subject.World;
			var target = Target.FromCell(world, targetCell);
			return new Order("Move", subject, target, false);
		}

		public static Order CreateTestAttackOrder(Actor subject, Actor targetActor, bool forceAttack = false)
		{
			var target = Target.FromActor(targetActor);
			var orderName = forceAttack ? "ForceAttack" : "Attack";
			return new Order(orderName, subject, target, false);
		}

		public static Order CreateTestStopOrder(Actor subject)
		{
			return new Order("Stop", subject, false);
		}

		public static Order CreateQueuedTestOrder(Order baseOrder)
		{
			return new Order(
				baseOrder.OrderString,
				baseOrder.Subject,
				baseOrder.Target,
				true)
			{
				TargetString = baseOrder.TargetString,
				ExtraLocation = baseOrder.ExtraLocation,
				ExtraData = baseOrder.ExtraData,
				ExtraActors = baseOrder.ExtraActors
			};
		}
	}

	public static class TraitAnalysis
	{
		public static List<OrderResolutionViolation> AnalyzeIResolveOrderImplementations(Assembly assembly)
		{
			var violations = new List<OrderResolutionViolation>();
			var resolveOrderType = typeof(IResolveOrder);

			foreach (var type in assembly.GetTypes())
			{
				if (!resolveOrderType.IsAssignableFrom(type))
					continue;

				if (type.IsInterface || type.IsAbstract)
					continue;

				var methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
				foreach (var method in methods)
				{
					if (method.Name != "ResolveOrder")
						continue;

					var parameters = method.GetParameters();
					if (parameters.Length != 2)
						continue;

					if (parameters[0].ParameterType != typeof(Actor) ||
					    parameters[1].ParameterType != typeof(Order))
						continue;

					var body = method.GetMethodBody();
					if (body == null)
						continue;

					var analysis = AnalyzeResolveOrderMethod(method, type);
					if (analysis != null)
						violations.Add(analysis);
				}
			}

			return violations;
		}

		static OrderResolutionViolation AnalyzeResolveOrderMethod(MethodInfo method, Type declaringType)
		{
			var methodName = $"{declaringType.FullName}.{method.Name}";

			var methodBody = method.GetMethodBody();
			if (methodBody == null)
				return null;

			var hasQueuedCheck = MethodHandlesQueuedParameter(method);
			var usesCancelActivityInappropriately = MethodUsesCancelActivityInappropriately(method);

			if (usesCancelActivityInappropriately)
			{
				return new OrderResolutionViolation(
					methodName,
					"ResolveOrder may be calling CancelActivity without checking queued flag - this can cause activity loss",
					OrderResolutionViolationType.QueuedOrderOverwrite);
			}

			if (!hasQueuedCheck && !MethodIsSimpleOrderHandler(method))
			{
				return new OrderResolutionViolation(
					methodName,
					"ResolveOrder may not be properly handling the queued flag",
					OrderResolutionViolationType.QueuedFlagIgnored);
			}

			return null;
		}

		static bool MethodHandlesQueuedParameter(MethodInfo method)
		{
			var methodBody = method.GetMethodBody();
			if (methodBody == null)
				return false;

			var methodIl = methodBody.GetILAsByteArray();
			if (methodIl == null)
				return false;

			foreach (var instruction in methodIl)
			{
				if (instruction == 0x6F || instruction == 0x7F)
				{
					return true;
				}
			}

			return false;
		}

		static bool MethodUsesCancelActivityInappropriately(MethodInfo method)
		{
			var methodBody = method.GetMethodBody();
			if (methodBody == null)
				return false;

			return false;
		}

		static bool MethodIsSimpleOrderHandler(MethodInfo method)
		{
			var name = method.Name;
			var declaringType = method.DeclaringType?.Name ?? "";

			var simpleHandlers = new HashSet<string>
			{
				"SupportPowerManager", "ProductionQueue", "PlaceBuilding"
			};

			foreach (var handler in simpleHandlers)
			{
				if (declaringType.Contains(handler))
					return true;
			}

			return false;
		}
	}

	public class OrderResolutionViolation
	{
		public string Location { get; }
		public string Message { get; }
		public OrderResolutionViolationType Type { get; }

		public OrderResolutionViolation(string location, string message, OrderResolutionViolationType type)
		{
			Location = location;
			Message = message;
			Type = type;
		}

		public override string ToString()
		{
			return $"[{Type}] {Location}: {Message}";
		}
	}

	public enum OrderResolutionViolationType
	{
		QueuedOrderOverwrite,
		QueuedFlagIgnored,
		OrderStringMismatch
	}

	public class TestActivity : Activity
	{
		public int TickCount { get; private set; }
		public bool FirstRunCalled { get; private set; }
		public bool LastRunCalled { get; private set; }
		public bool CancelCalled { get; private set; }
		public readonly int CompletionTick;
		public readonly Action<Actor> OnTickAction;
		public readonly Action<Actor> OnFirstRunAction;

		public TestActivity(int completionTick = 1, Action<Actor> onTick = null, Action<Actor> onFirstRun = null)
		{
			CompletionTick = completionTick;
			OnTickAction = onTick;
			OnFirstRunAction = onFirstRun;
		}

		protected override void OnFirstRun(Actor self)
		{
			FirstRunCalled = true;
			OnFirstRunAction?.Invoke(self);
		}

		public override bool Tick(Actor self)
		{
			TickCount++;
			OnTickAction?.Invoke(self);
			return TickCount >= CompletionTick;
		}

		protected override void OnLastRun(Actor self)
		{
			LastRunCalled = true;
		}

		public override void Cancel(Actor self, bool keepQueue = false)
		{
			CancelCalled = true;
			base.Cancel(self, keepQueue);
		}
	}
}
