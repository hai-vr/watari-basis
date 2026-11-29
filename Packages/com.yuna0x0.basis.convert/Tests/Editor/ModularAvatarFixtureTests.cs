using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using yuna0x0.Basis.Convert.Model;
using yuna0x0.Basis.Convert.Pipeline;
using yuna0x0.Basis.Convert.Sources;

namespace yuna0x0.Basis.Convert.Tests
{
    /// <summary>
    /// Clothing that installs a toggle through Modular Avatar, which is how clothing is usually
    /// built. Ships with this package, so it needs no purchased asset.
    /// </summary>
    public class ModularAvatarFixtureTests
    {
        private const string FixturePath =
            "Packages/com.yuna0x0.basis.convert/Tests/Editor/Fixtures/SampleClothing/SampleClothing.prefab";

        [Test]
        public void TheHierarchyComponentsAreLeftToModularAvatar()
        {
            AvatarConversionPlan plan = AvatarConversionPlanner.Plan(FixturePath);

            foreach (ConversionDiagnostic diagnostic in plan.AllDiagnostics())
            {
                TestContext.WriteLine($"[{diagnostic.Severity}] {diagnostic.Code}: {diagnostic.Message}");
            }

            Assert.That(plan.ModularAvatarHierarchyFound, Is.EqualTo(1),
                "The merged armature rearranges the hierarchy, which Modular Avatar does on Basis.");
            Assert.That(plan.Diagnostics.Find(d => d.Code == "source.unknownScript"), Is.Null,
                "Every Modular Avatar component is named rather than reported as unknown.");
        }

        [Test]
        public void TheObjectToggleIsLeftForBasisNdmf()
        {
            AvatarConversionPlan plan = AvatarConversionPlanner.Plan(FixturePath);

            Assert.That(plan.ModularAvatarReactiveFound, Is.EqualTo(1));
            Assert.That(plan.ModularAvatarMenuItemsFound, Is.EqualTo(1));
            Assert.That(plan.ModularAvatarToggles, Is.Empty,
                "Basis NDMF support builds the Object Toggle and its Menu Item.");
            Assert.That(plan.VixxyControls, Is.Empty);
        }

        [Test]
        public void ConvertingWritesNoControl()
        {
            AvatarConversionPlan plan = AvatarConversionPlanner.Plan(FixturePath);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(FixturePath));

            try
            {
                ConversionResult result = AvatarConverter.Apply(plan, instance);
                Assert.That(result.VixxyControlsWritten, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }
    }
}
