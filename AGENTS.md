# tl.target

Job: name who an action is about by role, fill the roles in when something is spawned, and turn a role into a live object or entity at runtime. The folders named `Tl.Target.Clips*` hold the tl clips that need such an object, such as Move To. It does not own time, own stats, or decide when things are created or destroyed, except for what a prefab lists under **Spawns With** and what stays through **Drop On Death**.

- `Tl.Target`, `Tl.Target.Entities` and `Tl.Target.Authoring` depend on no other library. Whatever needs tl lives in a `Tl.Target.Clips*` folder that compiles only when tl is installed. tl knows nothing about roles.
- `TargetRole.Self` stays 0, so data saved before roles existed keeps acting on its own object. Never renumber a role.
- The GameObject and ECS versions follow the same rules. Change both, and both test folders, together.
- One folder per assembly. No code comments. Unity 7, C# 9, unmanaged data in ECS.
- Only Unity writes `.meta` files. Never write one by hand.
- Before pushing, run `bash Checks~/run.sh <clone of IAFahim/tl>` and `bash Checks~/clips.sh <clone of IAFahim/tl>`.
- Read the rules in https://github.com/IAFahim/unity-cli-skill before Unity work.
