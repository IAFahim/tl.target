using Tl.Targeting.Editor;
using Tl.Unity;
using UnityEditor;
using UnityEditor.Timeline;
using UnityEngine;

namespace Tl.Targeting.Clips.Editor
{
    static class ClipSelf
    {
        [InitializeOnLoadMethod]
        static void Register()
        {
            RouteDrawer.FindSelf -= Find;
            RouteDrawer.FindSelf += Find;
        }

        static GameObject Find(Object asset)
        {
            var director = TimelineEditor.inspectedDirector;
            var timeline = TimelineEditor.inspectedAsset;
            if (director == null || timeline == null || !(asset is TlClip)) return null;
            foreach (var track in timeline.GetOutputTracks())
            {
                if (!(track is TlTrack ours)) continue;
                foreach (var clip in track.GetClips())
                    if (clip.asset == asset) return TlTrack.TargetOf(director, ours);
            }
            return null;
        }
    }
}
