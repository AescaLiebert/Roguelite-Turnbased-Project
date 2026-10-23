using System;
using System.IO;
using FightingAllstar.Presentation.Combat;
using UnityEditor;
using UnityEngine;

public static partial class BuildJadeScreenAnimated
{
    // Scrub the same imported curves and explicit visual clock used by the presenter.
    // Each capture owns a fresh unsaved fixture; original scene lighting is restored.
    public static string CaptureFrame(string stateName,float elapsed,bool battle=false,string shot=null)
    {
        var state=(BattleEntityVisualState)Enum.Parse(typeof(BattleEntityVisualState),stateName);
        var profile=AssetDatabase.LoadAssetAtPath<BattleEntityPresentationProfile>(Profile);
        var clip=state==BattleEntityVisualState.Appearing?profile.spawn:
            state==BattleEntityVisualState.Breaking?profile.capacityBreak:
            state==BattleEntityVisualState.Despawning?profile.despawn:
            profile.idle;
        var duration=state==BattleEntityVisualState.Absorbing?profile.absorbHit.length:clip.length;
        var t=Mathf.Clamp01(elapsed/duration);
        var visibility=state==BattleEntityVisualState.Appearing?Mathf.Clamp01(t*3):
            state==BattleEntityVisualState.Breaking||state==BattleEntityVisualState.Despawning?1-t:1;
        var directory=Evidence+"Frames/"+stateName+"/"+Mathf.RoundToInt(elapsed*1000).ToString("D4")+(battle?"-battle/":"-neutral/");
        return BuildJadeScreenLookdev.Capture(true,battle,Profile,directory,visibility,shot??(battle?"battle-player":"neutral-front"),root=>
        {
            foreach(var timeline in root.GetComponentsInChildren<JadeScreenVisualTimeline>())
            {
                timeline.Initialize(timeline.GetComponentsInChildren<Renderer>(true));
                timeline.OnState(state,0);
                if(state==BattleEntityVisualState.Absorbing)
                    timeline.OnAbsorb(timeline.transform.TransformPoint(new Vector3(3.2f,1.45f,0)),0);
                clip.SampleAnimation(timeline.gameObject,Mathf.Min(elapsed,duration));
                var actualVisibility=timeline.EvaluateVisibility(state,elapsed,duration,visibility);
                var properties=new MaterialPropertyBlock();
                foreach(var renderer in timeline.GetComponentsInChildren<Renderer>(true))
                {renderer.GetPropertyBlock(properties);properties.SetFloat("_Visibility",actualVisibility);renderer.SetPropertyBlock(properties);}
                timeline.Sample(state,elapsed,duration,elapsed,actualVisibility,state==BattleEntityVisualState.Absorbing?Mathf.Sin(t*Mathf.PI):0);
            }
        });
    }
    public static string CaptureSequence(string stateName,bool battle=false)
    {
        var times=stateName=="Appearing"?new[]{0,.2f,.35f,.55f,.8f,1.05f,1.35f}:
            stateName=="Breaking"?new[]{0,.16f,.35f,.6f,.85f}:
            stateName=="Despawning"?new[]{0,.15f,.35f,.65f}:new[]{0,.08f,.18f,.3f,.42f};
        var result="";foreach(var time in times)result+=CaptureFrame(stateName,time,battle)+"\n";
        File.WriteAllText(Evidence+stateName+(battle?"-battle":"-neutral")+"-frames.txt",result);return result;
    }
}
