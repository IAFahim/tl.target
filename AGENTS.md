# tl.target

Job: name who an action is about by role, fill the roles in when something is spawned, and turn a role into a live object or entity at runtime. It does not move anything, own time, own stats, or decide when things are created or destroyed.

- It depends on no other library. tl and tl.motion may use it; glue belongs there.
- `TargetRole.Self` stays 0, so data saved before roles existed keeps acting on its own object. Never renumber a role.
- The GameObject and ECS versions follow the same rules. Change both, and both test folders, together.
- One folder per assembly. No code comments. Unity 7, C# 9, unmanaged data in ECS.
- Only Unity writes `.meta` files. Never write one by hand.
- Before pushing, run `bash Checks~/run.sh <clone of IAFahim/tl>`.
- Read the rules in https://github.com/IAFahim/unity-cli-skill before Unity work.
