using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Both hands under an EXISTING small load, applied after the Animator (Play.Show in LateUpdate).
    /// Only the selected nearby carrier; no per-frame lookups/allocations. Original feet, spine and animation timing preserved.</summary>
    public sealed class MarketLoadGrip
    {
        struct Arm
        {
            public Transform Upper,Lower,Hand,Palm;
            public Arm(CharacterBody body,string side) { Upper=body.Bone(side+"_UpperArm");Lower=body.Bone(side+"_LowerArm");Hand=body.Bone(side+"_Hand");Palm=body.Bone(side+"_MiddleProximal"); }
            public void To(Vector3 contact, Vector3 hint, Vector3 palmDirection, float weight)
            {
                Vector3 a=Upper.position,b=Lower.position,c=Hand.position, fingers=Palm.position-c;
                if(fingers.sqrMagnitude<1e-7f) return;
                Quaternion hand=Hand.rotation;
                Quaternion turn=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(fingers,palmDirection),weight);
                Quaternion finalHand=turn*hand;
                Vector3 want=Vector3.Lerp(c,contact-turn*fingers,weight);
                Vector3 axis=want-a;float d=axis.magnitude, len1=Vector3.Distance(a,b),len2=Vector3.Distance(b,c);
                if(d<1e-5f || len1<1e-4f || len2<1e-4f) return;
                axis/=d;d=Mathf.Clamp(d,Mathf.Abs(len1-len2)+.0001f,len1+len2-.0001f);
                Vector3 pole=Vector3.ProjectOnPlane(hint,axis);
                if(pole.sqrMagnitude<1e-6f) pole=Vector3.ProjectOnPlane(b-a,axis);
                pole=Vector3.Lerp(Vector3.ProjectOnPlane(b-a,axis).normalized,pole.normalized,weight).normalized;
                float along=(d*d+len1*len1-len2*len2)/(2f*d);
                Vector3 targetB=a+axis*along+pole*Mathf.Sqrt(Mathf.Max(0f,len1*len1-along*along));
                Upper.rotation=Quaternion.FromToRotation(b-a,targetB-a)*Upper.rotation;
                Lower.rotation=Quaternion.FromToRotation(Hand.position-Lower.position,a+axis*d-Lower.position)*Lower.rotation;
                Hand.rotation=finalHand;
            }
        }
        readonly Transform _root;
        readonly Renderer _load;
        readonly Arm _left,_right;
        readonly Quaternion _rest;
        readonly Vector3 _localCenter, _contactL, _contactR;
        public MarketLoadGrip(Transform root,CharacterBody body,Renderer load,bool wood)
        {
            _root=root;_load=load;
            _left=new Arm(body,"Left");_right=new Arm(body,"Right");
            _rest=Quaternion.Inverse(root.rotation)*load.transform.rotation;
            var mf=load.GetComponent<MeshFilter>();
            _localCenter=mf!=null&&mf.sharedMesh!=null?mf.sharedMesh.bounds.center:load.transform.InverseTransformPoint(load.bounds.center);
            // Exact lower surface points of the source Villagers.fbx, expressed relative to load-centre in facing space.
            _contactL=wood?new Vector3(-.270f,-.083f,.027f):new Vector3(-.176f,-.138f,-.046f);
            _contactR=wood?new Vector3(.280f,-.088f,-.008f):new Vector3(.176f,-.138f,-.046f);
        }
        public void Show(Kotd.Core.MarketWorkPose pose,bool near)
        {
            _load.enabled=near&&pose.Holding;
            if(!near)return;
            float w=pose.Act==Kotd.Core.MarketWorkAct.Carry?1f:pose.Act==Kotd.Core.MarketWorkAct.Take?
                Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.26f,.53f,pose.Beat)):pose.Act==Kotd.Core.MarketWorkAct.Put?
                1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.56f,.81f,pose.Beat)):0f;
            if(w<=.0001f)return;
            var forward=_root.forward;var up=_root.up;var right=_root.right;
            Vector3 shoulders=(_left.Upper.position+_right.Upper.position)*.5f;
            Vector3 originalHands=(_left.Hand.position+_right.Hand.position)*.5f;
            float down=Mathf.Clamp(Vector3.Dot(shoulders-originalHands,up),.18f,.33f);
            Vector3 center=shoulders+forward*.35f-up*down;
            _left.To(center+_root.rotation*_contactL,-right-up*.43f-forward*.08f,right*.75f+forward*.4f+up*.18f,w);
            _right.To(center+_root.rotation*_contactR,right-up*.43f-forward*.08f,-right*.75f+forward*.4f+up*.18f,w);
            if(!_load.enabled)return;
            Transform t=_load.transform;t.rotation=_root.rotation*_rest;
            t.position+=center-t.TransformPoint(_localCenter);
        }
    }
}
