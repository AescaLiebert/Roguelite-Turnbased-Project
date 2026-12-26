using FightingAllstar.Core.Combat;
using FightingAllstar.Core.Content;
using System.Collections.Generic;
using UnityEngine;

namespace FightingAllstar.Presentation.Combat
{
    public sealed partial class BattleStagePresenter
    {
        public BattleEntityPresenter Entities { get; private set; }
        private struct TeamFrontFrame
        {
            public Pose pose;
            public Vector3 rowCenter;
            public float usableWidth;
        }
        private readonly Dictionary<TeamSide,TeamFrontFrame> _entityTeamFronts = new Dictionary<TeamSide,TeamFrontFrame>();
        private readonly Dictionary<TeamSide,float[]> _entityGroundHeights = new Dictionary<TeamSide,float[]>();

        // Starting placement envelope: .9m half-slot + .4m edge clearance. Authored anchors
        // can override these values. Capture once, including vacant slots and excluding reserves.
        private void CaptureEntityTeamFrames(BattleState state)
        {
            _entityTeamFronts.Clear();
            _entityGroundHeights.Clear();
            if(state==null)return;
            var rows=new Dictionary<TeamSide,Vector3[]>();
            var centers=new Dictionary<TeamSide,Vector3>();
            var authored=new Dictionary<TeamSide,BattleTeamFrontAnchor>();
            var named=new Dictionary<string,Transform>();
            foreach(var root in gameObject.scene.GetRootGameObjects())
                foreach(var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if(!named.ContainsKey(t.name))named.Add(t.name,t);
                    var anchor=t.GetComponent<BattleTeamFrontAnchor>();
                    if(anchor!=null)authored[anchor.side]=anchor;
                }
            foreach(var side in new[]{TeamSide.Player,TeamSide.Opponent})
            {
                var points=new Vector3[3];var assigned=new bool[3];
                authored.TryGetValue(side,out var custom);
                var prefix=side==TeamSide.Player?"CharHeroPosition":"EnemyHeroPosition";
                for(var i=0;i<3;i++)
                {
                    var slot=custom!=null&&custom.activeSlots!=null&&i<custom.activeSlots.Length?custom.activeSlots[i]:null;
                    if(slot==null&&custom==null)named.TryGetValue(prefix+(i+1),out slot);
                    if(slot!=null){points[i]=slot.position;assigned[i]=true;}
                }
                foreach(var fighter in state.Team(side).Fighters)
                    if(!fighter.IsReserve&&fighter.FormationSlot>=0&&fighter.FormationSlot<3&&!assigned[fighter.FormationSlot]&&_poses.TryGetValue(fighter.Id,out var home))
                    {points[fighter.FormationSlot]=home.position;assigned[fighter.FormationSlot]=true;}
                // Preview/legacy scenes without full authored anchors retain a stable inferred row.
                var first=-1;for(var i=0;i<3;i++)if(assigned[i]){first=i;break;}
                var step=custom!=null?custom.transform.right*custom.missingSlotSpacing:Vector3.right*3f;
                for(var i=0;i<3;i++)for(var j=i+1;j<3;j++)
                    if(assigned[i]&&assigned[j])step=(points[j]-points[i])/(j-i);
                var center=first>=0?points[first]+step*(1-first):new Vector3(0,0,side==TeamSide.Player?-5:5);
                for(var i=0;i<3;i++)if(!assigned[i])points[i]=center+step*(i-1);
                rows[side]=points;centers[side]=(points[0]+points[1]+points[2])/3f;
                _entityGroundHeights[side]=new[]{points[0].y,points[1].y,points[2].y};
            }
            foreach(var side in new[]{TeamSide.Player,TeamSide.Opponent})
            {
                var other=side==TeamSide.Player?TeamSide.Opponent:TeamSide.Player;
                var direction=Vector3.ProjectOnPlane(centers[other]-centers[side],Vector3.up).normalized;
                if(direction.sqrMagnitude<.01f)direction=side==TeamSide.Player?Vector3.forward:Vector3.back;
                authored.TryGetValue(side,out var custom);
                if(custom!=null)
                {
                    var forward=Vector3.ProjectOnPlane(custom.transform.forward,Vector3.up).normalized;
                    if(forward.sqrMagnitude>.01f)direction=forward;
                }
                var right=Vector3.Cross(Vector3.up,direction);var lo=float.MaxValue;var hi=float.MinValue;
                foreach(var point in rows[side]){var x=Vector3.Dot(point,right);lo=Mathf.Min(lo,x);hi=Mathf.Max(hi,x);}
                var center=centers[side];center+=right*((lo+hi)*.5f-Vector3.Dot(center,right));
                var position=custom!=null?custom.transform.position:center+direction*1.35f;
                var half=custom!=null?custom.slotHalfWidth:.9f;var margin=custom!=null?custom.edgeMargin:.4f;
                _entityTeamFronts[side]=new TeamFrontFrame{pose=new Pose(position,Quaternion.LookRotation(direction,Vector3.up)),rowCenter=center,usableWidth=hi-lo+2*(half+margin)};
            }
        }

        public bool TryTeamFrontPlacement(TeamSide side,out Pose placement,out float usableWidth)
        {
            placement=default;usableWidth=0;
            if(!_entityTeamFronts.TryGetValue(side,out var frame))return false;
            placement=frame.pose;usableWidth=frame.usableWidth;return true;
        }
        private void InitializeEntities()
        {
            Entities = GetComponent<BattleEntityPresenter>();
            if (Entities == null) Entities = gameObject.AddComponent<BattleEntityPresenter>();
            Entities.Initialize(this);
        }
        public bool TryFighterPosition(string id, out Vector3 position)
        { position = Vector3.zero; if (!TryView(id,out var view)) return false; position=view.position;return true; }
        public bool TryEntityPlacement(FighterState owner, BattleEntityPresentationProfile profile, out Pose placement,
            BattleEntityPlacement? placementMode = null)
        {
            placement = default;
            var mode=placementMode??(profile!=null?profile.Placement:BattleEntityPlacement.OwnerRelativeFixed);
            if(owner!=null&&mode==BattleEntityPlacement.TeamFrontFixed)
                return TryTeamFrontPlacement(owner.Side,out placement,out _);
            if (owner == null || !_poses.TryGetValue(owner.Id, out var home)) return false;
            // Owner summons share the team's forward axis. Outer formation slots
            // must not turn diagonally toward the arena center.
            var direction = _entityTeamFronts.TryGetValue(owner.Side,out var teamFrame)
                ? teamFrame.pose.rotation*Vector3.forward
                : Vector3.ProjectOnPlane(_arenaCenter-home.position,Vector3.up).normalized;
            if (direction.sqrMagnitude < .01f) direction = owner.Side == TeamSide.Player ? Vector3.forward : Vector3.back;
            var rotation = Quaternion.LookRotation(direction,Vector3.up);
            var anchor = home.position;
            // Fighter roots may be raised to compensate for mesh pivots. A ground
            // summon uses the authored formation floor, plus its own sole offset.
            if(profile!=null&&profile.groundToFormation&&_entityGroundHeights.TryGetValue(owner.Side,out var groundHeights)&&
                owner.FormationSlot>=0&&owner.FormationSlot<groundHeights.Length)
                anchor.y=groundHeights[owner.FormationSlot]-profile.presentationBounds.min.y*profile.modelScale;
            placement = new Pose(anchor+rotation*(profile != null ? profile.placementOffset : new Vector3(1,0,1)),rotation);
            if(profile!=null&&profile.groundToFormation)
            {
                var floor=placement.position.y+profile.presentationBounds.min.y*profile.modelScale;
                var distance=float.MaxValue;
                foreach(var hit in Physics.RaycastAll(placement.position+Vector3.up*2,Vector3.down,10,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                {
                    if(hit.collider.gameObject.scene!=gameObject.scene||hit.normal.y<.5f||hit.distance>=distance)continue;
                    var actor=false;
                    foreach(var view in _views.Values)
                        if(view!=null&&hit.collider.transform.IsChildOf(view.transform)){actor=true;break;}
                    if(actor)continue;
                    floor=hit.point.y;distance=hit.distance;
                }
                var grounded=placement.position;
                grounded.y=floor-profile.presentationBounds.min.y*profile.modelScale;
                placement.position=grounded;
            }
            return true;
        }
    }
}
