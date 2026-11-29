using System.Collections.Generic;
using UnityEditor.Animations;
using UnityEngine;
using yuna0x0.Basis.Convert.Sources;

namespace yuna0x0.Basis.Convert.Pipeline
{
    /// <summary>A menu toggle Modular Avatar would install, and the prefab it came from.</summary>
    public sealed class ModularAvatarToggle
    {
        public ResolvedToggle Toggle;

        /// <summary>The prefab the toggle and everything it switches belong to.</summary>
        public ConversionSource Source;
    }

    /// <summary>
    /// Finds what the merged animators of a piece of clothing do for its Modular Avatar menu
    /// items.
    /// <para>
    /// Basis NDMF support (dev.hai-vr.basis.ndmf) builds Modular Avatar's menu items and
    /// reactive components, so both are left on the avatar. Merged animators are the part it
    /// does not build, since Basis has no animator layer slots: the layer a menu item steers is
    /// rebuilt as a Vixxy control on the same parameter, with the values the item sets.
    /// </para>
    /// <para>
    /// A merged animator addresses objects relative to the object holding it, so its clip paths
    /// are rebased onto that object before anything is resolved.
    /// </para>
    /// </summary>
    public static class ModularAvatarToggleResolver
    {
        /// <summary>Paths in a merged animator's clips are relative to the component's object.</summary>
        private const int PathModeRelative = 0;

        public static List<ModularAvatarToggle> Resolve(
            List<UnityYamlDocument> documents, PrefabObjectResolver resolver,
            ConversionSource source)
        {
            List<ModularAvatarToggle> resolved = new List<ModularAvatarToggle>();
            if (documents == null || resolver == null || source?.Root == null)
            {
                return resolved;
            }

            List<MergedAnimator> animators = ReadAnimators(documents, resolver, source);
            List<MaMenuItemData> items = ReadMenuItems(documents);

            if (items.Count == 0 || animators.Count == 0)
            {
                return resolved;
            }

            // Entries are grouped by parameter for the same reason the avatar's own menu is:
            // several of them commonly share one and pick different values from it. An entry
            // with no parameter of its own drives no animator layer.
            SortByHierarchy(items, resolver);
            Dictionary<string, List<MaMenuItemData>> byParameter =
                new Dictionary<string, List<MaMenuItemData>>();

            foreach (MaMenuItemData item in items)
            {
                if ((!item.IsToggle && !item.IsButton) || string.IsNullOrWhiteSpace(item.Parameter))
                {
                    continue;
                }

                if (!byParameter.TryGetValue(item.Parameter, out List<MaMenuItemData> shared))
                {
                    shared = new List<MaMenuItemData>();
                    byParameter[item.Parameter] = shared;
                }

                shared.Add(item);
            }

            foreach (KeyValuePair<string, List<MaMenuItemData>> group in byParameter)
            {
                int defaultValue = AssignValues(group.Value);

                foreach (MergedAnimator animator in animators)
                {
                    List<FxToggleLayer> layers = FxControllerReader.FindToggleLayers(
                        animator.Controller, new[] {group.Key});

                    if (layers.Count == 0)
                    {
                        continue;
                    }

                    FxToggleLayer layer = layers[0];
                    ResolvedToggle toggle = new ResolvedToggle
                    {
                        MenuName = NameOf(group.Value, group.Key, resolver),
                        Parameter = group.Key,
                        LayerName = layer.LayerName,
                        MenuItemFromModularAvatar = true,
                        DefaultValue = defaultValue,
                        Saved = group.Value.Exists(item => item.IsSaved),
                        NetworkSynced = group.Value.Exists(item => item.IsSynced),
                    };

                    toggle.GuardedBy.AddRange(layer.GuardedBy);

                    foreach (FxParameterState state in layer.States)
                    {
                        toggle.Choices.Add(new ResolvedChoice
                        {
                            Name = ChoiceName(group.Value, state.Value, layer),
                            Value = state.Value,
                            Effects = Rebase(ToggleResolver.EffectsOf(state), animator.Prefix),
                            Clip = state.Clip,
                        });
                    }

                    resolved.Add(new ModularAvatarToggle {Source = source, Toggle = toggle});
                    break;
                }
            }

            return resolved;
        }

        /// <summary>
        /// Gives each entry of one parameter the value it sets, and returns the parameter's
        /// default. This follows Modular Avatar's ParameterAssignerPass as Basis NDMF support
        /// runs it, so a rebuilt control agrees with the menu entry built from the same items.
        /// </summary>
        public static int AssignValues(List<MaMenuItemData> items)
        {
            int? defaultValue = null;
            MaMenuItemData authored = items.Find(item => item.IsDefault && !item.AutomaticValue);
            if (authored != null)
            {
                defaultValue = (int)authored.Value;
            }

            if (items.Count == 1 && items[0].IsDefault && items[0].AutomaticValue)
            {
                defaultValue = 1;
            }

            HashSet<int> used = new HashSet<int>();
            if (defaultValue.HasValue)
            {
                used.Add(defaultValue.Value);
            }

            foreach (MaMenuItemData item in items)
            {
                if (!item.AutomaticValue)
                {
                    used.Add((int)item.Value);
                }
            }

            for (int i = 0; !defaultValue.HasValue && i < 256; i++)
            {
                if (used.Add(i))
                {
                    defaultValue = i;
                }
            }

            int next = 1;
            foreach (MaMenuItemData item in items)
            {
                if (!item.AutomaticValue)
                {
                    continue;
                }

                if (item.IsDefault)
                {
                    item.Value = defaultValue.GetValueOrDefault();
                    continue;
                }

                while (used.Contains(next) && next < 256)
                {
                    next++;
                }

                item.Value = next;
                used.Add(next);
            }

            return defaultValue.GetValueOrDefault();
        }

        /// <summary>
        /// Orders the entries as the hierarchy does, depth first, which is the order Modular
        /// Avatar assigns values in. Entries whose object cannot be resolved go last.
        /// </summary>
        private static void SortByHierarchy(
            List<MaMenuItemData> items, PrefabObjectResolver resolver)
        {
            Dictionary<MaMenuItemData, string> keys = new Dictionary<MaMenuItemData, string>();
            for (int i = 0; i < items.Count; i++)
            {
                string key = string.Empty;
                if (resolver.TryResolveTransform(items[i].OwnerGameObjectFileId, out Transform walk))
                {
                    for (; walk != null; walk = walk.parent)
                    {
                        key = walk.GetSiblingIndex().ToString("D6") + "/" + key;
                    }
                }
                else
                {
                    key = "~";
                }

                keys[items[i]] = key + "#" + i.ToString("D6");
            }

            items.Sort((a, b) => string.CompareOrdinal(keys[a], keys[b]));
        }

        private static Transform FindFrom(Transform root, string path)
        {
            if (root == null)
            {
                return null;
            }

            Transform found = root.Find(path);
            if (found != null)
            {
                return found;
            }

            string prefix = root.name + "/";
            return path.StartsWith(prefix) ? root.Find(path.Substring(prefix.Length)) : null;
        }
        private sealed class MergedAnimator
        {
            public AnimatorController Controller;

            /// <summary>Path of the object holding the component, within its own prefab.</summary>
            public string Prefix = string.Empty;
        }

        private static List<MergedAnimator> ReadAnimators(
            List<UnityYamlDocument> documents, PrefabObjectResolver resolver,
            ConversionSource source)
        {
            List<MergedAnimator> animators = new List<MergedAnimator>();

            foreach (UnityYamlDocument document in documents)
            {
                if (!IsKind(document, SourceComponentKind.MaMergeAnimator))
                {
                    continue;
                }

                MaMergeAnimatorData data =
                    ModularAvatarDocumentReader.ReadMergeAnimator(document);

                AnimatorController controller = ToggleResolver.LoadController(data.ControllerGuid);
                if (controller == null)
                {
                    continue;
                }

                // Relative paths are measured from the relative path root when one is set,
                // else from the component's own object (MergeAnimatorProcessor).
                string prefix = string.Empty;
                if (data.PathMode == PathModeRelative)
                {
                    Transform root = source.Root.transform;
                    Transform from = null;
                    if (data.RelativePathRootFileId != 0L)
                    {
                        resolver.TryResolveTransform(data.RelativePathRootFileId, out from);
                    }

                    if (from == null && !string.IsNullOrEmpty(data.RelativePathRootPath))
                    {
                        from = FindFrom(root, data.RelativePathRootPath);
                    }

                    if (from == null)
                    {
                        resolver.TryResolveTransform(data.OwnerGameObjectFileId, out from);
                    }

                    if (from != null && from.IsChildOf(root))
                    {
                        prefix = PathWithin(root, from);
                    }
                }

                animators.Add(new MergedAnimator { Controller = controller, Prefix = prefix });
            }

            return animators;
        }

        private static List<MaMenuItemData> ReadMenuItems(List<UnityYamlDocument> documents)
        {
            List<MaMenuItemData> items = new List<MaMenuItemData>();

            foreach (UnityYamlDocument document in documents)
            {
                if (IsKind(document, SourceComponentKind.MaMenuItem))
                {
                    items.Add(ModularAvatarDocumentReader.ReadMenuItem(document));
                }
            }

            return items;
        }

        /// <summary>
        /// A stripped document is excluded: it is a back reference to a component defined in a
        /// prefab this one is built from and holds none of its data, which is read from that
        /// file instead.
        /// </summary>
        private static bool IsKind(UnityYamlDocument document, SourceComponentKind kind)
        {
            return !document.Stripped
                && document.ClassId == UnityYamlScanner.ClassIdMonoBehaviour
                && document.TryGetScriptIdentity(out string guid, out long fileId)
                && KnownScriptIdentities.Resolve(guid, fileId) == kind;
        }

        /// <summary>
        /// A menu item with no label of its own is named after the object carrying it. Several
        /// items sharing a parameter name the choices instead, so the parameter names the
        /// control.
        /// </summary>
        private static string NameOf(
            List<MaMenuItemData> items, string parameter, PrefabObjectResolver resolver)
        {
            if (items.Count != 1)
            {
                return parameter;
            }

            MaMenuItemData item = items[0];
            if (!string.IsNullOrEmpty(item.Name))
            {
                return item.Name;
            }

            return resolver.TryResolveTransform(item.OwnerGameObjectFileId, out Transform host)
                ? host.name
                : parameter;
        }

        private static string ChoiceName(
            List<MaMenuItemData> items, int value, FxToggleLayer layer)
        {
            foreach (MaMenuItemData item in items)
            {
                if (Mathf.RoundToInt(item.Value) == value && !string.IsNullOrEmpty(item.Name))
                {
                    return item.Name;
                }
            }

            if (!layer.IsSelector)
            {
                return value == 0 ? "OFF" : "ON";
            }

            return $"{layer.Parameter} {value}";
        }

        internal static string PathWithin(Transform root, Transform target)
        {
            if (target == root)
            {
                return string.Empty;
            }

            string path = target.name;
            Transform walk = target.parent;

            while (walk != null && walk != root)
            {
                path = walk.name + "/" + path;
                walk = walk.parent;
            }

            return walk == root ? path : string.Empty;
        }

        /// <summary>
        /// Moves a clip's paths from the object the animator was merged onto into the prefab's
        /// own space, which is where everything else in this source is addressed from.
        /// </summary>
        internal static ClipEffects Rebase(ClipEffects effects, string prefix)
        {
            if (effects == null || string.IsNullOrEmpty(prefix))
            {
                return effects;
            }

            for (int i = 0; i < effects.Activated.Count; i++)
            {
                effects.Activated[i] = Join(prefix, effects.Activated[i]);
            }

            for (int i = 0; i < effects.Deactivated.Count; i++)
            {
                effects.Deactivated[i] = Join(prefix, effects.Deactivated[i]);
            }

            foreach (ComponentEnableEffect enable in effects.ComponentEnables)
            {
                enable.Path = Join(prefix, enable.Path);
            }

            for (int i = 0; i < effects.AnimatedRotationPaths.Count; i++)
            {
                effects.AnimatedRotationPaths[i] =
                    Join(prefix, effects.AnimatedRotationPaths[i]);
            }

            foreach (BlendShapeEffect shape in effects.BlendShapes)
            {
                shape.Path = Join(prefix, shape.Path);
            }

            foreach (MaterialSwapEffect swap in effects.MaterialSwaps)
            {
                swap.Path = Join(prefix, swap.Path);
            }

            foreach (MaterialPropertyEffect material in effects.MaterialProperties)
            {
                material.Path = Join(prefix, material.Path);
            }

            return effects;
        }

        internal static string Join(string prefix, string path)
        {
            return string.IsNullOrEmpty(path) ? prefix : prefix + "/" + path;
        }
    }
}
