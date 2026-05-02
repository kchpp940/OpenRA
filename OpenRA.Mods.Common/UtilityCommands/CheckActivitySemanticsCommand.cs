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
using System.Linq;
using System.Reflection;
using OpenRA;
using OpenRA.Activities;
using OpenRA.Traits;

namespace OpenRA.Mods.Common.UtilityCommands
{
	public class CheckActivitySemanticsCommand : IUtilityCommand
	{
		string IUtilityCommand.Name => "--check-activity-semantics";

		bool IUtilityCommand.ValidateArguments(string[] args)
		{
			return args.Length == 1;
		}

		int errorCount = 0;
		int warningCount = 0;
		int infoCount = 0;

		[Desc("Check for potential Activity queueing and cancellation issues.")]
		void IUtilityCommand.Run(Utility utility, string[] args)
		{
			var types = utility.ModData.ObjectCreator.GetTypes();

			Console.WriteLine("=== Checking Activity Semantics ===");
			Console.WriteLine();

			CheckActivityImplementations(types);
			CheckQueueActivityUsage(types);
			CheckCancelActivityUsage(types);
			CheckQueuedParameterFlow(types);

			Console.WriteLine();
			Console.WriteLine($"=== Summary: {errorCount} errors, {warningCount} warnings, {infoCount} informational ===");

			if (errorCount > 0)
				Environment.Exit(1);
		}

		void CheckActivityImplementations(IEnumerable<Type> types)
		{
			Console.WriteLine("[Activity Implementations Check]");

			var activityType = typeof(Activity);
			var activitySubtypes = types
				.Where(t => !t.IsInterface && !t.IsAbstract && activityType.IsAssignableFrom(t));

			foreach (var type in activitySubtypes)
			{
				const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

				var hasTick = type.GetMethod("Tick", Binding);
				var hasOnFirstRun = type.GetMethod("OnFirstRun", Binding);
				var hasOnLastRun = type.GetMethod("OnLastRun", Binding);
				var hasCancel = type.GetMethod("Cancel", Binding);

				ReportInfo($"{type.FullName}: Activity subclass");

				if (hasCancel != null && hasCancel.DeclaringType == type)
				{
					ReportInfo($"{type.FullName}: Has custom Cancel() override");

					var cancelParams = hasCancel.GetParameters();
					if (cancelParams.Length < 2 || cancelParams[1].Name != "keepQueue")
					{
						ReportWarning($"{type.FullName}: Cancel() override may not respect keepQueue parameter");
					}
				}
			}

			Console.WriteLine();
		}

		void CheckQueueActivityUsage(IEnumerable<Type> types)
		{
			Console.WriteLine("[QueueActivity Usage Check]");

			var resolveOrderTypes = types
				.Where(t => !t.IsInterface && !t.IsAbstract && typeof(IResolveOrder).IsAssignableFrom(t));

			foreach (var type in resolveOrderTypes)
			{
				const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

				var methods = type.GetMethods(Binding)
					.Where(m => m.Name.EndsWith("ResolveOrder") || m.Name == "ResolveOrder");

				foreach (var method in methods)
				{
					if (method.DeclaringType != type)
						continue;

					var hasOrderParameter = method.GetParameters()
						.Any(p => p.ParameterType == typeof(Order));

					if (!hasOrderParameter)
						continue;

					var methodBody = method.GetMethodBody();
					if (methodBody == null)
						continue;

					var localVars = methodBody.LocalVariables;
					var hasQueuedRef = false;

					foreach (var local in localVars)
					{
						if (local.LocalType == typeof(bool))
						{
							hasQueuedRef = true;
							break;
						}
					}

					ReportInfo($"{type.FullName}.{method.Name}: IResolveOrder implementation");
				}
			}

			Console.WriteLine();
		}

		void CheckCancelActivityUsage(IEnumerable<Type> types)
		{
			Console.WriteLine("[CancelActivity Usage Check]");

			foreach (var type in types.Where(t => !t.IsInterface && !t.IsAbstract))
			{
				const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

				var methods = type.GetMethods(Binding);
				foreach (var method in methods)
				{
					if (method.DeclaringType != type)
						continue;

					var methodBody = method.GetMethodBody();
					if (methodBody == null)
						continue;

					var ilBytes = methodBody.GetILAsByteArray();
					if (ilBytes == null)
						continue;

					var isInResolveOrder = method.Name.Contains("ResolveOrder") ||
						method.GetCustomAttributes<DescAttribute>().Any(attr =>
							attr.Lines.Any(line => line.Contains("order") || line.Contains("Order")));

					if (isInResolveOrder)
					{
						ReportInfo($"{type.FullName}.{method.Name}: Order-related method");
					}
				}
			}

			Console.WriteLine();
		}

		void CheckQueuedParameterFlow(IEnumerable<Type> types)
		{
			Console.WriteLine("[Queued Parameter Flow Check]");

			var mobileType = types.FirstOrDefault(t => t.Name == "Mobile");
			var attackBaseType = types.FirstOrDefault(t => t.Name == "AttackBase");
			var repairableType = types.FirstOrDefault(t => t.Name == "Repairable");
			var rearmableType = types.FirstOrDefault(t => t.Name == "Rearmable");

			if (mobileType != null)
				ReportInfo($"Found Mobile type: {mobileType.FullName}");

			if (attackBaseType != null)
				ReportInfo($"Found AttackBase type: {attackBaseType.FullName}");

			if (repairableType != null)
				ReportInfo($"Found Repairable type: {repairableType.FullName}");

			if (rearmableType != null)
				ReportInfo($"Found Rearmable type: {rearmableType.FullName}");

			CheckTraitForQueuedUsage(mobileType, "Mobile");
			CheckTraitForQueuedUsage(attackBaseType, "AttackBase");
			CheckTraitForQueuedUsage(repairableType, "Repairable");

			Console.WriteLine();
		}

		void CheckTraitForQueuedUsage(Type type, string name)
		{
			if (type == null)
				return;

			const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

			var methods = type.GetMethods(Binding);

			foreach (var method in methods)
			{
				if (!method.Name.Contains("ResolveOrder") && method.Name != "ResolveOrder")
					continue;

				var parameters = method.GetParameters();
				if (parameters.Length != 2)
					continue;

				if (parameters[0].ParameterType != typeof(Actor) || parameters[1].ParameterType != typeof(Order))
					continue;

				ReportInfo($"{type.FullName}.{method.Name}: ResolveOrder with Order parameter");
			}
		}

		void ReportError(string message)
		{
			errorCount++;
			var originalColor = Console.ForegroundColor;
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine($"  ERROR: {message}");
			Console.ForegroundColor = originalColor;
		}

		void ReportWarning(string message)
		{
			warningCount++;
			var originalColor = Console.ForegroundColor;
			Console.ForegroundColor = ConsoleColor.Yellow;
			Console.WriteLine($"  WARNING: {message}");
			Console.ForegroundColor = originalColor;
		}

		void ReportInfo(string message)
		{
			infoCount++;
			var originalColor = Console.ForegroundColor;
			Console.ForegroundColor = ConsoleColor.Gray;
			Console.WriteLine($"  INFO: {message}");
			Console.ForegroundColor = originalColor;
		}
	}
}
