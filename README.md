# tl.target

A clip or a prefab says **who** it means (Self, Owner, Target) and the game fills in the real object while it runs. Nothing needs to be dragged in from the scene, so a prefab never holds a broken reference.

| Role | Means | Example for an arrow |
|---|---|---|
| Self | this object, the default | the arrow |
| Owner | who it belongs to | the archer |
| Source | what created it | the turret the archer used |
| Target | who it is aimed at | the wolf |
| Custom | one extra object, with a meaning you choose | a banner |
| None | nobody | |

If a role is empty, or its object was destroyed, `TryGet` returns false.

**Status:** the package stands alone for now. tl's Timeline tracks don't have a role dropdown yet, and no Motion clip follows a target yet. It has not been opened in Unity: the `.meta` files are missing until that first import, so it can't be installed by Git address yet.

## Normal GameObjects

Add **Tl > Targets** to the object. When you spawn something, hand the roles on:

```csharp
var arrow = Instantiate(arrowPrefab).GetComponent<TlTargets>();
arrow.SpawnedBy(archer);

if (arrow.TryGet(TargetRole.Target, out var wolf))
    arrow.transform.LookAt(wolf.transform);
```

`SpawnedBy` sets Source to the spawner and keeps the spawner's Owner, Target and Custom. If the spawner has no Owner, the spawner becomes the Owner. Pass a second object to aim at someone new.

## Entities

In a SubScene the same **Tl > Targets** component bakes into `Targets`. In code, `Targets.ForSpawn(spawner, newTarget)` does what `SpawnedBy` does.

A system keeps a `TargetLookup`, created with `new TargetLookup(ref state)` in `OnCreate` and refreshed with `Update(ref state)` in `OnUpdate`. `lookup.TryGet(self, TargetRole.Target, out var found)` also checks that the entity still exists.

## Folders

| Folder | Holds |
|---|---|
| `Tl.Target` | the roles and the GameObject component |
| `Tl.Target.Entities` | `Targets` and `TargetLookup`, only when Entities is installed |
| `Tl.Target.Authoring` | the baker, only when Entities is installed |
| `Tl.Target.Tests`, `Tl.Target.Entities.Tests` | the tests |
| `Checks~` | runs those tests without Unity |

## Tests

```sh
git clone https://github.com/IAFahim/tl.git ../tl
bash Checks~/run.sh ../tl
```

This uses tl's small copy of Unity's API. It does not compile the baker, and it does not check Burst or Unity itself.
