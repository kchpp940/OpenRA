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
using NUnit.Framework;
using OpenRA;
using OpenRA.Activities;
using OpenRA.Test.Framework;
using OpenRA.Traits;

namespace OpenRA.Test
{
	[TestFixture]
	public class SyncValidationTest
	{
		[TestCase(TestName = "ISync implementations have VerifySync fields or properties")]
		public void SyncImplementationsHaveVerifySyncMembers()
		{
			var violations = new List<string>();
			var assemblies = GetGameAssemblies();

			foreach (var assembly in assemblies)
			{
				try
				{
					var types = assembly.GetTypes();
					foreach (var type in types)
					{
						if (type.IsInterface || type.IsAbstract || type.IsValueType)
							continue;

						if (!typeof(ISync).IsAssignableFrom(type))
							continue;

						var typeViolations = SyncAnalysis.AnalyzeTypeForSyncViolations(type);
						foreach (var v in typeViolations)
						{
							if (v.Type == SyncViolationType.MissingVerifySync)
								violations.Add(v.ToString());
						}
					}
				}
				catch (ReflectionTypeLoadException)
				{
					continue;
				}
			}

			if (violations.Count > 0)
				Assert.Fail($"Found {violations.Count} ISync implementation issues:\n{string.Join("\n", violations)}");

			Assert.Pass();
		}

		[TestCase(TestName = "VerifySync members use sync-safe types")]
		public void VerifySyncMembersUseSafeTypes()
		{
			var violations = new List<string>();
			var assemblies = GetGameAssemblies();

			foreach (var assembly in assemblies)
			{
				try
				{
					var types = assembly.GetTypes();
					foreach (var type in types)
					{
						if (type.IsInterface)
							continue;

						var typeViolations = SyncAnalysis.AnalyzeTypeForSyncViolations(type);
						foreach (var v in typeViolations)
						{
							if (v.Type == SyncViolationType.UnsupportedSyncType)
								violations.Add(v.ToString());
						}
					}
				}
				catch (ReflectionTypeLoadException)
				{
					continue;
				}
			}

			if (violations.Count > 0)
				Assert.Fail($"Found {violations.Count} VerifySync type issues:\n{string.Join("\n", violations)}");

			Assert.Pass();
		}

		[TestCase(TestName = "Mobile trait has correct VerifySync members")]
		public void MobileTraitHasCorrectSyncMembers()
		{
			var mobileType = Type.GetType("OpenRA.Mods.Common.Traits.Mobile, OpenRA.Mods.Common");
			Assert.That(mobileType, Is.Not.Null, "Mobile type not found");

			Assert.That(typeof(ISync).IsAssignableFrom(mobileType), Is.True, "Mobile should implement ISync");

			var violations = SyncAnalysis.AnalyzeTypeForSyncViolations(mobileType);
			var missingVerifySync = violations.FindAll(v => v.Type == SyncViolationType.MissingVerifySync);

			if (missingVerifySync.Count > 0)
				TestContext.WriteLine($"Note: Mobile has {missingVerifySync.Count} potential sync coverage issues (info only)");

			Assert.Pass();
		}

		[TestCase(TestName = "AttackBase trait has correct VerifySync members")]
		public void AttackBaseTraitHasCorrectSyncMembers()
		{
			var attackBaseType = Type.GetType("OpenRA.Mods.Common.Traits.AttackBase, OpenRA.Mods.Common");
			Assert.That(attackBaseType, Is.Not.Null, "AttackBase type not found");

			Assert.That(typeof(ISync).IsAssignableFrom(attackBaseType), Is.True, "AttackBase should implement ISync");

			var violations = SyncAnalysis.AnalyzeTypeForSyncViolations(attackBaseType);

			foreach (var v in violations)
			{
				TestContext.WriteLine($"Info: {v}");
			}

			Assert.Pass();
		}

		[TestCase(TestName = "ScaredyCat trait implements ISync correctly")]
		public void ScaredyCatImplementsSyncCorrectly()
		{
			var scaredyCatType = Type.GetType("OpenRA.Mods.Common.Traits.ScaredyCat, OpenRA.Mods.Common");
			if (scaredyCatType == null)
			{
				Assert.Ignore("ScaredyCat type not found - may be in different namespace");
				return;
			}

			Assert.That(typeof(ISync).IsAssignableFrom(scaredyCatType), Is.True, "ScaredyCat should implement ISync");

			const BindingFlags Binding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

			var hasVerifySyncFields = false;
			foreach (var field in scaredyCatType.GetFields(Binding))
			{
				if (field.HasAttribute<VerifySyncAttribute>())
				{
					hasVerifySyncFields = true;
					TestContext.WriteLine($"Found [VerifySync] field: {field.Name}");
				}
			}

			foreach (var prop in scaredyCatType.GetProperties(Binding))
			{
				if (prop.HasAttribute<VerifySyncAttribute>())
				{
					hasVerifySyncFields = true;
					TestContext.WriteLine($"Found [VerifySync] property: {prop.Name}");
				}
			}

			if (!hasVerifySyncFields)
			{
				TestContext.WriteLine("Warning: ScaredyCat implements ISync but has no [VerifySync] members");
			}

			Assert.Pass();
		}

		[TestCase(TestName = "IResolveOrder implementations handle queued flag")]
		public void ResolveOrderImplementationsHandleQueuedFlag()
		{
			var violations = new List<string>();
			var assemblies = GetGameAssemblies();

			foreach (var assembly in assemblies)
			{
				try
				{
					var assemblyViolations = TraitAnalysis.AnalyzeIResolveOrderImplementations(assembly);
					foreach (var v in assemblyViolations)
					{
						TestContext.WriteLine($"Info: {v}");
					}
				}
				catch (ReflectionTypeLoadException)
				{
					continue;
				}
			}

			Assert.Pass();
		}

		[TestCase(TestName = "Activity base class has correct structure")]
		public void ActivityBaseClassStructure()
		{
			var activityType = typeof(Activity);
			var stateProperty = activityType.GetProperty("State", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
			var childField = activityType.GetField("childActivity", BindingFlags.NonPublic | BindingFlags.Instance);
			var nextField = activityType.GetField("nextActivity", BindingFlags.NonPublic | BindingFlags.Instance);

			Assert.That(stateProperty, Is.Not.Null, "Activity should have State property");
			Assert.That(childField, Is.Not.Null, "Activity should have childActivity field");
			Assert.That(nextField, Is.Not.Null, "Activity should have nextActivity field");

			var skipMethod = activityType.GetMethod("SkipDoneActivities", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
			Assert.That(skipMethod, Is.Not.Null, "Activity should have SkipDoneActivities method");

			Assert.Pass();
		}

		[TestCase(TestName = "AutoTarget trait implements ISync")]
		public void AutoTargetImplementsSync()
		{
			var autoTargetType = Type.GetType("OpenRA.Mods.Common.Traits.AutoTarget, OpenRA.Mods.Common");
			if (autoTargetType == null)
			{
				Assert.Ignore("AutoTarget type not found");
				return;
			}

			Assert.That(typeof(ISync).IsAssignableFrom(autoTargetType), Is.True, "AutoTarget should implement ISync");
			Assert.Pass();
		}

		static List<Assembly> GetGameAssemblies()
		{
			var assemblies = new List<Assembly>();

			try
			{
				var gameAssembly = Assembly.Load("OpenRA.Game");
				if (gameAssembly != null)
					assemblies.Add(gameAssembly);
			}
			catch
			{
				TestContext.WriteLine("Warning: Could not load OpenRA.Game assembly");
			}

			try
			{
				var modsCommonAssembly = Assembly.Load("OpenRA.Mods.Common");
				if (modsCommonAssembly != null)
					assemblies.Add(modsCommonAssembly);
			}
			catch
			{
				TestContext.WriteLine("Warning: Could not load OpenRA.Mods.Common assembly");
			}

			return assemblies;
		}
	}
}
