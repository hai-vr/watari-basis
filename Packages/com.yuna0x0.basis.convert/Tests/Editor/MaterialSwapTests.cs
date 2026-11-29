using System.Collections.Generic;
using System.IO;
using HVR.Vixxy;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using yuna0x0.Basis.Convert.Model;
using yuna0x0.Basis.Convert.Pipeline;
using yuna0x0.Basis.Convert.Sources;

namespace yuna0x0.Basis.Convert.Tests
{
    /// <summary>
    /// Material swaps from animator clips and VRCFury, and the controls Modular Avatar menu
    /// items drive. The assets are generated into a temporary folder.
    /// </summary>
    public class MaterialSwapTests
    {
        private const string FolderName = "WatariMaterialSwapTests";
        private const string Folder = "Assets/" + FolderName;
        private const string Slot0 = "m_Materials.Array.data[0]";

        private Material _red;
        private Material _blue;
        private GameObject _instance;

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.CreateFolder("Assets", FolderName);
            _red = MaterialAsset("Red");
            _blue = MaterialAsset("Blue");
        }

        [TearDown]
        public void TearDown()
        {
            if (_instance != null)
            {
                Object.DestroyImmediate(_instance);
                _instance = null;
            }

            AssetDatabase.DeleteAsset(Folder);
        }

        private static Material MaterialAsset(string name)
        {
            Material material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(material, $"{Folder}/{name}.mat");
            return material;
        }

        private static AnimationClip SwapClip(string path, params Material[] materials)
        {
            AnimationClip clip = new AnimationClip();
            ObjectReferenceKeyframe[] keys = new ObjectReferenceKeyframe[materials.Length];
            for (int i = 0; i < materials.Length; i++)
            {
                keys[i] = new ObjectReferenceKeyframe { time = i, value = materials[i] };
            }

            AnimationUtility.SetObjectReferenceCurve(clip,
                EditorCurveBinding.PPtrCurve(path, typeof(MeshRenderer), Slot0), keys);
            return clip;
        }

        [Test]
        public void ASlotHeldAtOneMaterialIsRead()
        {
            ClipEffects effects = AnimationClipReader.Read(SwapClip("Scarf", _blue, _blue));

            Assert.That(effects.OtherCurves, Is.Zero);
            Assert.That(effects.MaterialSwaps.Count, Is.EqualTo(1));
            Assert.That(effects.MaterialSwaps[0].Path, Is.EqualTo("Scarf"));
            Assert.That(effects.MaterialSwaps[0].Slot, Is.Zero);
            Assert.That(effects.MaterialSwaps[0].Material, Is.EqualTo(_blue));
        }

        [Test]
        public void ASlotThatChangesOverTimeIsNotASwap()
        {
            ClipEffects effects = AnimationClipReader.Read(SwapClip("Scarf", _red, _blue));

            Assert.That(effects.MaterialSwaps, Is.Empty);
            Assert.That(effects.OtherCurves, Is.EqualTo(1));
        }

        [Test]
        public void ValuesAreAssignedAsModularAvatarAssignsThem()
        {
            List<MaMenuItemData> items = new List<MaMenuItemData>
            {
                new MaMenuItemData { Parameter = "Hair" },
                new MaMenuItemData { Parameter = "Hair", AutomaticValue = false, Value = 1f },
                new MaMenuItemData { Parameter = "Hair", IsDefault = true },
            };

            int defaultValue = ModularAvatarToggleResolver.AssignValues(items);

            Assert.That(defaultValue, Is.Zero, "Nothing authored a default, so the lowest unused value is it.");
            Assert.That(items[0].Value, Is.EqualTo(2f), "1 is taken by the authored item.");
            Assert.That(items[2].Value, Is.Zero);
        }

        [Test]
        public void ALoneDefaultItemStartsOn()
        {
            List<MaMenuItemData> items = new List<MaMenuItemData>
            {
                new MaMenuItemData { Parameter = "Hat", IsDefault = true },
            };

            Assert.That(ModularAvatarToggleResolver.AssignValues(items), Is.EqualTo(1));
            Assert.That(items[0].Value, Is.EqualTo(1f));
        }

        [Test]
        public void AMergedAnimatorSwapBecomesAControlTheMenuItemDrives()
        {
            AnimatorController controller =
                AnimatorController.CreateAnimatorControllerAtPath($"{Folder}/Swap.controller");
            controller.AddParameter("Scarf", AnimatorControllerParameterType.Bool);
            AnimationClip clip = SwapClip("Scarf", _blue);
            AssetDatabase.CreateAsset(clip, $"{Folder}/ScarfBlue.anim");
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState off = machine.AddState("Off");
            AnimatorState on = machine.AddState("On");
            on.motion = clip;
            machine.defaultState = off;
            off.AddTransition(on).AddCondition(AnimatorConditionMode.If, 0f, "Scarf");
            on.AddTransition(off).AddCondition(AnimatorConditionMode.IfNot, 0f, "Scarf");
            AssetDatabase.SaveAssetIfDirty(controller);
            AssetDatabase.SaveAssetIfDirty(clip);

            // The sample clothing, with its Object Toggle replaced by a Merge Animator and a
            // renderer on the scarf.
            string yaml = File.ReadAllText(
                "Packages/com.yuna0x0.basis.convert/Tests/Editor/Fixtures/SampleClothing/SampleClothing.prefab")
                .Replace("\r\n", "\n");
            yaml = yaml.Substring(0, yaml.IndexOf("--- !u!114 &520003"))
                + MonoBehaviour(520003, 520000, "1bb122659f724ebf85fe095ac02dc339",
                    $"  animator: {{fileID: 9100000, guid: {Guid(controller)}, type: 2}}\n"
                    + "  layerType: 5\n  pathMode: 1\n");
            yaml = WithRenderer(yaml, 510001, 510000, 510002);

            AvatarConversionPlan plan = Plan("Clothing", yaml);

            Assert.That(plan.ModularAvatarToggles.Count, Is.EqualTo(1));
            PlannedVixxyControl control = plan.VixxyControls.Find(c => c.Plan.Parameter == "Scarf");
            Assert.That(control, Is.Not.Null);
            Assert.That(control.Plan.MenuItemFromModularAvatar, Is.True);
            Assert.That(control.Plan.ChoiceValues, Is.EqualTo(new[] { 0, 1 }));
            AssertSwap(control);

            Apply(plan);
            AssertWritten(menuItems: 0);

            AvatarConverter.RemoveReplaceable(plan, _instance, "Remove");
            Assert.That(_instance.GetComponents<HVRVixxyControl>(), Is.Empty,
                "A repeated conversion recognises the control without a Vixxy menu item.");
        }

        [Test]
        public void AVrcFuryMaterialActionBecomesASwap()
        {
            string yaml = File.ReadAllText(
                "Packages/com.yuna0x0.basis.convert/Tests/Editor/Fixtures/SampleVrcFuryToggleOnly.prefab")
                .Replace("\r\n", "\n");
            yaml = yaml.Substring(0, yaml.IndexOf("          - rid: 1002"))
                + "          - rid: 1002\n"
                + yaml.Substring(yaml.IndexOf("        saved: 1"));
            yaml = yaml.Substring(0, yaml.IndexOf("    - rid: 1002\n      type:"))
                + "    - rid: 1002\n"
                + "      type: {class: MaterialAction, ns: VF.Model.StateAction, asm: VRCFury}\n"
                + "      data:\n"
                + "        version: 1\n"
                + "        renderer: {fileID: 200002}\n"
                + "        materialIndex: 0\n"
                + "        mat:\n"
                + "          version: 1\n"
                + "          id: \n"
                + $"          objRef: {{fileID: 2100000, guid: {Guid(_blue)}, type: 2}}\n";
            yaml = yaml.Replace("  m_Children: []\n  m_Father: {fileID: 0}",
                    "  m_Children:\n  - {fileID: 200001}\n  m_Father: {fileID: 0}")
                + "--- !u!1 &200000\nGameObject:\n  serializedVersion: 6\n  m_Component:\n"
                + "  - component: {fileID: 200001}\n  m_Name: Scarf\n  m_IsActive: 1\n"
                + "--- !u!4 &200001\nTransform:\n  m_GameObject: {fileID: 200000}\n"
                + "  serializedVersion: 2\n  m_Children: []\n  m_Father: {fileID: 100001}\n";
            yaml = WithRenderer(yaml, 200001, 200000, 200002);

            AvatarConversionPlan plan = Plan("Fury", yaml);

            Assert.That(plan.VixxyControls.Count, Is.EqualTo(1));
            Assert.That(plan.VixxyControls[0].Plan.MenuItemFromModularAvatar, Is.False);
            AssertSwap(plan.VixxyControls[0]);

            Apply(plan);
            AssertWritten(menuItems: 1);
        }

        private static string Guid(Object asset) =>
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));

        private static string MonoBehaviour(long id, long owner, string script, string fields) =>
            $"--- !u!114 &{id}\nMonoBehaviour:\n  m_ObjectHideFlags: 0\n"
            + $"  m_GameObject: {{fileID: {owner}}}\n  m_Enabled: 1\n"
            + $"  m_Script: {{fileID: 11500000, guid: {script}, type: 3}}\n  m_Name: \n" + fields;

        private string WithRenderer(string yaml, long transform, long owner, long id)
        {
            string entry = $"  - component: {{fileID: {transform}}}\n";
            Assert.That(yaml, Does.Contain(entry));
            return yaml.Replace(entry, entry + $"  - component: {{fileID: {id}}}\n")
                + $"--- !u!23 &{id}\nMeshRenderer:\n  m_GameObject: {{fileID: {owner}}}\n"
                + "  m_Enabled: 1\n  m_Materials:\n"
                + $"  - {{fileID: 2100000, guid: {Guid(_red)}, type: 2}}\n";
        }

        private static AvatarConversionPlan Plan(string name, string yaml)
        {
            string path = $"{Folder}/{name}.prefab";
            File.WriteAllText(path, yaml);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            AvatarConversionPlan plan = AvatarConversionPlanner.Plan(path);
            foreach (ConversionDiagnostic diagnostic in plan.AllDiagnostics())
            {
                TestContext.WriteLine($"[{diagnostic.Severity}] {diagnostic.Code}: {diagnostic.Message}");
            }

            return plan;
        }

        private void AssertSwap(PlannedVixxyControl control)
        {
            Assert.That(control.Plan.Subjects.Count, Is.EqualTo(1));
            VixxyMaterialSwapPlan swap = control.Plan.Subjects[0].MaterialSwaps[0];
            Assert.That(swap.Slot, Is.Zero);
            Assert.That(swap.Choices, Is.EqualTo(new[] { _red, _blue }),
                "Off keeps the authored material, on shows the swapped one.");
        }

        private void Apply(AvatarConversionPlan plan)
        {
            _instance = (GameObject)PrefabUtility.InstantiatePrefab(plan.SourceRoot);
            Assert.That(AvatarConverter.Apply(plan, _instance).VixxyControlsWritten, Is.EqualTo(1));
        }

        private void AssertWritten(int menuItems)
        {
            Assert.That(_instance.GetComponents<HVRVixxyMenuItem>().Length, Is.EqualTo(menuItems));

            SerializedObject serialized = new SerializedObject(_instance.GetComponent<HVRVixxyControl>());
            SerializedProperty property = serialized.FindProperty("subjects")
                .GetArrayElementAtIndex(0).FindPropertyRelative("properties").GetArrayElementAtIndex(0);

            Assert.That(property.managedReferenceValue, Is.InstanceOf<HVRVixxyPropertyMaterial>());
            Assert.That(property.FindPropertyRelative("propertyName").stringValue, Is.EqualTo(Slot0));
            SerializedProperty choices = property.FindPropertyRelative("choices");
            Assert.That(choices.GetArrayElementAtIndex(0).objectReferenceValue, Is.EqualTo(_red));
            Assert.That(choices.GetArrayElementAtIndex(1).objectReferenceValue, Is.EqualTo(_blue));
            serialized.Dispose();
        }
    }
}
