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

**Status:** the package stands alone for now. tl's Timeline tracks don't have a role dropdown yet, and no clip moves toward a target yet.

## Install

Package Manager > **+** > **Install package from git URL**. The repository is private, so Git on that computer needs access to it.

```
https://github.com/IAFahim/tl.target.git#main
```

## How the roles get filled in

Put **Tl > Targets** on the prefab. Whoever spawns it is named once, and the rest links by itself:

- **Source** is the spawner. **Owner** is the spawner's Owner, or the spawner if it has none.
- **Target** is the new target you pass. Without one, the prefab's own Target stays. If that is empty too, **Aim At** decides, seen from the spawner: Target means whoever the spawner aims at, Self means the spawner, None means nobody.
- **Custom** is the prefab's own, or else the spawner's.

A child object with its own **Tl > Targets** is a part. Whatever a part leaves empty, or whose object was destroyed, it takes from the nearest object above it that has Targets. A bow in an archer's hand belongs to the archer and aims at the archer's target, also after the archer picks a new one.

## Normal GameObjects

```csharp
var arrow = archer.Spawn(arrowPrefab, position, rotation);

if (arrow.TryGet(TargetRole.Target, out var wolf))
    arrow.transform.LookAt(wolf.transform);
```

`archer` and `arrowPrefab` are `TlTargets`. `Spawn` fills in the roles before `Awake` and `OnEnable` run on the new object. If you spawn in your own way, for example from a pool, call `arrow.SpawnedBy(archer)` yourself.

## Entities

The same component bakes in a SubScene. The code that spawns adds one line:

```csharp
var arrow = commands.Instantiate(arrowPrefab);
commands.AddComponent(arrow, new SpawnedBy { Spawner = archer });
```

`LinkSpawnedSystem` links it at the next start of `SimulationSystemGroup`, right after `BeginSimulationEntityCommandBufferSystem`, and then switches `SpawnedBy` off. Until then its roles are empty. If the spawner is destroyed before that moment, only the new target and the prefab's own roles are kept.

A system keeps a `TargetLookup`, created with `new TargetLookup(ref state)` in `OnCreate` and refreshed with `Update(ref state)` in `OnUpdate`. `lookup.TryGet(self, TargetRole.Target, out var found)` also checks that the entity still exists.

One difference: a GameObject looks at its parent now, so an object moved under someone else becomes their part. An entity keeps the whole it was baked with.

## Folders

| Folder | Holds |
|---|---|
| `Tl.Target` | the roles, the GameObject component and `Spawn` |
| `Tl.Target.Entities` | `Targets`, `TargetLookup` and `LinkSpawnedSystem`, only when Entities is installed |
| `Tl.Target.Authoring` | the baker, only when Entities is installed |
| `Tl.Target.Tests`, `Tl.Target.Entities.Tests`, `Tl.Target.Authoring.Tests` | the tests |
| `Checks~` | runs most of those tests without Unity |

## Tests

```sh
git clone https://github.com/IAFahim/tl.git ../tl
bash Checks~/run.sh ../tl
```

This uses tl's small copy of Unity's API. It leaves out `Spawn` and the baker, and it does not check Burst or Unity itself.

In Unity, add `com.tl.target` to `testables` in the project's manifest and run both the EditMode and the PlayMode tests.
