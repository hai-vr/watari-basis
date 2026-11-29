---
sidebar_position: 7
---

# Modular Avatar

[Modular Avatar](https://modular-avatar.nadena.dev/) applies its components at Basis build time
when it, [NDMF](https://ndmf.nadena.dev/) and the Basis NDMF platform are installed in the project, and much of what it does
then needs no conversion. Its components are read here so the parts that cannot work on Basis are
handled rather than silently doing nothing.

Modular Avatar does not need to be installed. Its components are read from the prefab, and every
one is named in the report.

## Left to Modular Avatar

`Merge Armature`, `Bone Proxy`, `Mesh Settings` and the rest of the components that rearrange
the hierarchy or the meshes do platform-independent work. They are reported as left alone, and
nothing is written for them.

## Left to Basis NDMF support

`Menu Item`, `Object Toggle`, `Shape Changer`, `Material Setter`, `Material Swap` and
`Mesh Cutter` stay on the avatar. Basis NDMF support (`dev.hai-vr.basis.ndmf`) builds them into
Vixxy controls, menu entries and mesh regions. `Blendshape Sync` is applied there to Shape
Changers. They are reported as `modularAvatar.menuItems` and `modularAvatar.reactive`.

## Rebuilt

`Merge Animator` targets VRChat's animator layer slots, which Basis does not have. A layer that a
`Menu Item` parameter steers is traced and rebuilt as a Vixxy control, on the same terms as
[menu toggles](menu-toggles.md) from the avatar's own menu.

The control uses the parameter name as its address and has no Vixxy menu item: the `Menu Item`
drives it. Values, default, saved and synced are assigned as Modular Avatar assigns them, from the
items of one prefab.

Paths inside a merged animator's clips are relative to the object the animator was merged at, and
are rebased before anything is resolved.

## Reported, not rebuilt

- `Menu Installer`, `Menu Group`, `Menu Install Target` and `Merge Blend Tree`:
  `modularAvatar.menus`.
- Components that act on VRChat's own systems, its colliders, its head chop, its MMD layers.
  There is nothing for them to act on under Basis, and they are reported as
  `modularAvatar.vrchatOnly`.

## Not covered

- Gimmick controllers whose layers are steered by several parameters at once, which are reported
  rather than guessed at.
- A parameter shared by Menu Items in several prefabs, whose values are assigned per prefab.
