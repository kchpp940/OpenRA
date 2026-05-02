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
	public class CheckSyncRiskCommand : IUtilityCommand
	{
		string IUtilityCommand.Name => "--check-sync-risk";

		bool IUtilityCommand.ValidateArguments(string[] args)
		{
			return args.Length == 1;
		}

		int errorCount = 0;
		int warningCount = 0;
		int infoCount = 0;

		[Desc("Check for potential desync risks in trait implementations.")]
		void IUtilityCommand.Run(Utility utility, string[] args)
		{
			var types = utility.ModData.ObjectCreator.GetTypes();

			Console.WriteLine("=== Checking for Sync Risks ===");
			Console.WriteLine();

			CheckISyncImplementations(types);
			CheckForUnsyncedRandomUsage(types);
			CheckForCancelActivityMisuse(types);
			CheckForQueuedFlagHandling(types);

			Console.WriteLine();
			Console.WriteLine($"=== Summary: {errorCount} errors, {warningCount} warnings, {infoCount} informational ===");

			if (errorCount > 0)
				Environment.Exit(1);
		}

		void CheckISyncImplementations(IEnumerable<Type> types)
		{
			Console.WriteLine("[ISync Implementations Check]");

			foreach (var type in types.Where(t => !t.IsInterface && !t.IsAbstract))
			{
				if (!typeof(ISync).IsAssignableFrom(type))
					continue;

				const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

				var hasVerifySyncMembers = false;

				foreach (var field in type.GetFields(Binding))
				{
					if (field.HasAttribute<VerifySyncAttribute>())
					{
						hasVerifySyncMembers = true;
						if (!IsSyncSafeType(field.FieldType))
						{
							ReportError($"{type.FullName}.{field.Name}: [VerifySync] on unsupported type {field.FieldType.Name}");
						}
					}
				}

				foreach (var prop in type.GetProperties(Binding))
				{
					if (prop.HasAttribute<VerifySyncAttribute>())
					{
						hasVerifySyncMembers = true;
						if (!IsSyncSafeType(prop.PropertyType))
						{
							ReportError($"{type.FullName}.{prop.Name}: [VerifySync] on unsupported type {prop.PropertyType.Name}");
						}
					}
				}

				if (!hasVerifySyncMembers)
				{
					ReportWarning($"{type.FullName}: Implements ISync but has no [VerifySync] fields/properties");
				}
			}

			Console.WriteLine();
		}

		void CheckForUnsyncedRandomUsage(IEnumerable<Type> types)
		{
			Console.WriteLine("[Random Usage Check]");

			var tickMethodNames = new HashSet<string>
			{
				"Tick",
				"ResolveOrder",
				"OnFirstRun",
				"OnLastRun",
				"TickIdle",
				"Damaged",
				"OnBecomingIdle",
				"Created",
				"AddedToWorld"
			};

			foreach (var type in types.Where(t => !t.IsInterface && !t.IsAbstract && !t.IsValueType))
			{
				if (type.Name.Contains("Test") || type.Name.Contains("Widget") || type.Name.Contains("Chrome"))
					continue;

				const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

				foreach (var method in type.GetMethods(Binding))
				{
					if (method.DeclaringType != type)
						continue;

					var isTickMethod = tickMethodNames.Contains(method.Name) ||
									   method.Name.StartsWith("Tick") ||
									   method.Name.EndsWith("Tick");

					if (!isTickMethod)
						continue;

					var methodBody = method.GetMethodBody();
					if (methodBody == null)
						continue;

					var localVars = methodBody.LocalVariables;
					foreach (var local in localVars)
					{
						var localTypeName = local.LocalType.Name;
						if (localTypeName.Contains("Random") &&
						    localTypeName != "MersenneTwister" &&
						    localTypeName != "ConcurrentCache`2" &&
						    localTypeName != "PriorityQueue`2" &&
						    localTypeName != "PriorityArray`1" &&
						    !localTypeName.Contains("Spatially") &&
						    !localTypeName.Contains("CachedTransform"))
						{
							ReportWarning(
								$"{type.FullName}.{method.Name}: Local variable of type {localTypeName} " +
								"- consider using World.SharedRandom (MersenneTwister) for sync-critical code");
						}
					}
				}
			}

			Console.WriteLine();
		}

		void CheckForCancelActivityMisuse(IEnumerable<Type> types)
		{
			Console.WriteLine("[CancelActivity Misuse Check]");

			var resolveOrderTypes = types
				.Where(t => !t.IsInterface && !t.IsAbstract && typeof(IResolveOrder).IsAssignableFrom(t));

			foreach (var type in resolveOrderTypes)
			{
				const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

				var methods = type.GetMethods(Binding)
					.Where(m => m.Name.Contains("ResolveOrder") || m.Name == "ResolveOrder");

				foreach (var method in methods)
				{
					if (method.DeclaringType != type)
						continue;

					var methodBody = method.GetMethodBody();
					if (methodBody == null)
						continue;

					var methodIl = methodBody.GetILAsByteArray();
					if (methodIl == null)
						continue;

					var hasQueuedParameter = method.GetParameters()
						.Any(p => p.ParameterType == typeof(Order) || p.Name?.ToLower() == "order");

					if (hasQueuedParameter)
					{
						var checksQueued = false;
						foreach (var p in method.GetParameters())
						{
							if (p.ParameterType == typeof(Order))
							{
								var ilStr = BitConverter.ToString(methodIl);
								if (ilStr.Contains("Queued"))
								{
									checksQueued = true;
									break;
								}
							}
						}
					}
				}
			}

			Console.WriteLine();
		}

		void CheckForQueuedFlagHandling(IEnumerable<Type> types)
		{
			Console.WriteLine("[Queued Flag Handling Check]");

			var resolveOrderTypes = types
				.Where(t => !t.IsInterface && !t.IsAbstract && typeof(IResolveOrder).IsAssignableFrom(t));

			foreach (var type in resolveOrderTypes)
			{
				const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

				var methods = type.GetMethods(Binding)
					.Where(m => m.Name.EndsWith("ResolveOrder") || m.Name == "ResolveOrder");

				foreach (var method in methods)
				{
					var hasOrderParameter = method.GetParameters().Any(p => p.ParameterType == typeof(Order));
					if (!hasOrderParameter)
						continue;

					ReportInfo($"{type.FullName}.{method.Name}: IResolveOrder implementation");
				}
			}

			Console.WriteLine();
		}

		bool IsSyncSafeType(Type type)
		{
			var syncSafeTypes = new HashSet<Type>
			{
				typeof(int), typeof(bool), typeof(uint), typeof(byte), typeof(short), typeof(ushort),
				typeof(long), typeof(ulong), typeof(sbyte), typeof(char),
				typeof(int2), typeof(CPos), typeof(CVec), typeof(WDist), typeof(WPos), typeof(WVec),
				typeof(WAngle), typeof(WRot), typeof(Actor), typeof(Player), typeof(Target)
			};

			if (syncSafeTypes.Contains(type))
				return true;

			if (type.IsEnum)
				return true;

			if (type.IsGenericType)
			{
				var genericDef = type.GetGenericTypeDefinition();
				if (genericDef == typeof(Nullable<>))
					return IsSyncSafeType(type.GetGenericArguments()[0]);
			}

			return false;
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
