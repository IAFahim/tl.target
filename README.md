# tl.target

A clip or a prefab says **who** it means (Self, Owner, Target) and the game fills in the real object while it runs. Nothing needs to be dragged in from the scene, so a prefab never holds a broken reference.

| Role | Means | Example for an arrow |
|---|---|---|
| Self | this object, the default | the arrow |
| Owner | who it belongs to | the archer |
| Source | what created it | the turret the archer used |
| Target | who it is aimed at | the wolf |
| Custom | one extra object, with a meaning you choose | a banner |
| Whole | the top object this part belongs to | the archer, seen from the bow |
| None | nobody | |

If a role is empty, or its object is gone, `TryGet` returns false.

## Routes

A route goes further than one role. **Target › Hand** is the hand of whoever this object aims at. **Owner › Target** is whoever the owner aims at. A route has up to 4 steps, and each step can be a role or a name.

To make a name, use **Assets > Create > Tl > Target Name** and put it in the **Name** field of **Tl > Targets** on the hand. A name with **Global** on is one object in the whole game, such as the centre of the arena, and any route finds it.

A route has three answers:

| Answer | When |
|---|---|
| Found | the object is there |
| Empty | nothing was ever filled in |
| Lost | something was filled in, but it is gone, switched off or **Untargetable** |

**Untargetable** hides an object from every route that goes through Target or Custom, for example a corpse or a stealthed player. An object always finds itself.

The Inspector shows where a route leads right now, such as `Leg › Player › Boss`.

## Clips

With [tl](https://github.com/IAFahim/tl) installed, any tl track can act on someone a route finds. Select the track and set **Acts On** to **Target Route**. The route starts at the object that plays the timeline. So one timeline can make you walk with one track and spin your target with another. The track finds its object when the timeline starts, and stays with it until the timeline starts again. If the route finds nobody, the track doesn't play.

The Timeline also gets two clips. On normal GameObjects, add **Tl > Move To** or **Tl > Set Target** to the object. The Timeline window offers to do it for you.

| Clip | Does |
|---|---|
| **Target/Move To** | walks to whoever the route finds, at **Speed**, and stops at **Stop At** |
| **Target/Set Target** | when it starts, writes whoever a route finds into the Owner, Source, Target or Custom of this object or another one |

Both have a **To** field with three parts. The first is the route, and a new clip starts on Target. **Else** is who to take when the route finds nobody. **Take** is Follow, which asks again on every tick, or Lock, which stays with the first one found until it is gone.

At most 4 of the same clip run on one entity at once. Where two clips overlap on one track, an entity runs both, and a GameObject runs the first one until it ends.

### Going back

When a timeline plays backward, both clips undo exactly what they did, on entities and on GameObjects. N steps back bring back the state from N steps ago: Move To walks the same way back, also when it chased someone who moved, and Set Target puts the old role back.

- **Memory.** An object with Move To remembers at most its last 800 changes, 20 bytes each on an entity. When the list is full, the oldest 200 go. A step to someone who stands still is one change, to someone who moves it is two. At 60 ticks a second, one Move To can go back at least 10 seconds, or 5 behind someone who keeps moving. On an entity, Set Target remembers the last 32 changes to it. Older steps are not undone exactly.
- **Order.** Another system that moves the same object in the same step has to undo its own part. tl can't do that for you.
- **A timeline that starts out backward** has nothing to undo.

## Install

Package Manager > **+** > **Install package from git URL**.

```
https://github.com/IAFahim/tl.target.git#main
```

## How the roles get filled in

Put **Tl > Targets** on the prefab. Whoever spawns it is named once, and the rest links by itself:

- **Source** is the spawner. **Owner** is the spawner's Owner, or the spawner if it has none.
- **Target** is the new target you pass. Without one, the prefab's own Target stays. If that is empty too, **Aim At** decides, seen from the spawner: Target means whoever the spawner aims at, Self means the spawner, None means nobody.
- **Custom** is the prefab's own, or else the spawner's.

If the Owner was destroyed, whatever is spawned still names that Owner, so nobody else gets the credit. `TryGet` returns false for it. A reused object, for example from a pool, starts again from the prefab's own Target and Custom each time it is linked.

A child object with its own **Tl > Targets** is a part. Whatever a part leaves empty, it takes from the nearest object above it that has Targets. If a part names an object that is gone, the answer is Lost, not the parent's. A bow in an archer's hand belongs to the archer and aims at the archer's target, also after the archer picks a new one.

## Things that stay when their holder dies

Tick **Drop On Death** on the sword's **Tl > Targets**, and a killed character lets go of it before it disappears. The sword stays, with everything it holds. Whatever isn't ticked goes with the character.

| You destroy with | What drops the sword |
|---|---|
| `character.Despawn()` on a GameObject | it does, instead of Unity's `Destroy` |
| `commands.TlDestroy(character)` on an entity, with tl installed | `DropOnDeathSystem`, at the end of the fixed step |
| `TlDestroy` or `DestroyEntity` on the `EntityManager` | your own `Parts.DropWhatStays(manager, character)` on the line before |

A plain `Destroy(character)`, or `DestroyEntity` in a command buffer, takes the sword along. So does `TlDestroy` while the whole world goes backward: the character was never there, so its sword wasn't either. When only one timeline plays backward, use `DestroyEntity` for what it spawned. With tl's rewind, `KeepTargets` and `TlDestroy`, going back brings the character back with the sword in the hand.

## Normal GameObjects

```csharp
var arrow = archer.Spawn(arrowPrefab, position, rotation);

if (arrow.TryGet(TargetRole.Target, out var wolf))
    arrow.transform.LookAt(wolf.transform);
```

`hand.Attach(sword)` puts the sword in the hand and gives it the hand's Owner. `sword.Detach()` lets it go. `hand.Attach(sword, grip)` also names it, so that **Hand › Grip** finds the newest thing held there.

`archer` and `arrowPrefab` are `TlTargets`. `Spawn` fills in the roles before `Awake` and `OnEnable` run on the new object. If you spawn in your own way, for example from a pool, call `arrow.SpawnedBy(archer)` yourself.

## Entities

The same component bakes in a SubScene. The code that spawns adds one line:

```csharp
var arrow = commands.Instantiate(arrowPrefab);
commands.AddComponent(arrow, new SpawnedBy { Spawner = archer });
```

New entities are linked at three moments, each right after a command buffer that can spawn:

| System | When |
|---|---|
| `LinkSpawnedSystem` | start of `SimulationSystemGroup`, before the fixed step |
| `LinkSpawnedAtStepStartSystem` | start of every fixed step |
| `LinkSpawnedAtStepEndSystem` | end of every fixed step |

So what a command buffer spawns has its roles before your systems in the fixed step run. Linking switches `SpawnedBy` off. Until then the roles are empty.

If the spawner is destroyed before that moment, it is still named as Source and Owner, but its own Owner, Target and Custom can't be read any more. Pass `NewTarget` if the target matters then.

To reuse an entity, set `SpawnedBy` again and enable it. The baker adds `PrefabTargets`, which remembers the prefab's own Target and Custom. An entity made in code needs that component too, or it keeps the Target and Custom of its last use.

With tl's rewind, call this once when you create the buffer, or the roles don't go back in time: `buffer.KeepTargets();`

A system keeps a `TargetLookup`, created with `new TargetLookup(ref state)` in `OnCreate` and refreshed with `Update(ref state)` in `OnUpdate`. `lookup.TryGet(self, TargetRole.Target, out var found)` also checks that the entity still exists. It looks at most 16 levels up from a part.

**Follow** remembers its answer. Every object with Targets has a `TargetVersion`, a number made from its roles, its parts and what it belongs to. The same state always gives the same number, so going back in time brings the old number back too. The clip adds up the numbers along its path and looks the target up again only when the sum is different. Nothing has to change the number by hand: `SetComponentData`, a job, a destroyed object and a rewind are all noticed. In your own system, use `TargetVersions` with a `RouteMemory` in the same way as `MoveToSystem`.

To pick something up in a job, set and enable `AttachTo` on it, with the holder and a grip name. An empty holder drops it. It takes effect at the next linking moment. `Parts.Attach` and `Parts.Detach` do it at once on the main thread. The thing then belongs to its holder and is destroyed with it. It doesn't parent its transform. With `KeepTargets`, rewind puts it back in the hand, or takes it out again.

One difference: a GameObject looks at its parent now, so an object moved under someone else becomes their part. An entity stays with its whole until `AttachTo` changes it.

## Folders

| Folder | Holds |
|---|---|
| `Tl.Target` | the roles, the GameObject component and `Spawn` |
| `Tl.Target.Entities` | `Targets`, `TargetLookup` and the linking systems, only when Entities is installed |
| `Tl.Target.Authoring` | the baker, only when Entities is installed |
| `Tl.Target.Editor` | the route picker and the numbers of names |
| `Tl.Target.Clips` | the clips, only when tl is installed |
| `Tl.Target.Clips.Entities`, `Tl.Target.Clips.GameObject`, `Tl.Target.Clips.Editor` | what runs and shows the clips |
| the folders that end in `Tests` | the tests. `Tl.Target.GoesBack.Tests` plays every clip forward and back and compares each tick |
| `Checks~` | runs most of those tests without Unity |

## Tests

```sh
git clone https://github.com/IAFahim/tl.git ../tl
bash Checks~/run.sh ../tl
bash Checks~/clips.sh ../tl
```

This uses tl's small copy of Unity's API. It leaves out `Spawn`, the baker, the editor and the GameObject clips, and it does not check Burst or Unity itself.

In Unity, add `com.tl.target` to `testables` in the project's manifest and run both the EditMode and the PlayMode tests.
