using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;
namespace Kotd.Game
{
    // Constant low physics separate from LOD meshes. Existing structural Body and Gold Door keep their own colliders.
    public sealed class PublicRoomLayer : MonoBehaviour
    {
        readonly GameObject[] _art=new GameObject[2];int _lod=-99;
        public static PublicRoomLayer Attach(Transform parent,string id,GameObject[] models,Material material,Quaternion[] calibrated)
        {
            if(parent==null || !PublicVenueLayout.IsPublic(id))return null;
            var old=parent.GetComponentInChildren<PublicRoomLayer>(true);if(old!=null)return old;
            var host=new GameObject(id+"_Interior").transform;host.SetParent(parent,false);var room=host.gameObject.AddComponent<PublicRoomLayer>();
            bool north=id==PublicVenueLayout.GuildId;
            // Solid and navigation always agree. Visual geometry may cull or swap without changing room physics.
            foreach(var h in PublicVenueLayout.Layout(id)) if(h.Furniture)
                Box(host,h.Name,h.X,h.Z,h.Bottom,h.Width,h.Depth,h.Height,h.Angle);
            // Paper-thin heraldry and wall trim affect the orbit query only, never settlement walkers or targeting.
            for(int j=0;j<32;j++) if(!Physics.GetIgnoreLayerCollision(CastleHallLayer.CameraDecorLayer,j))
                Physics.IgnoreLayerCollision(CastleHallLayer.CameraDecorLayer,j,true);
            if(north) {
                Box(host,"Camera_GuildColours",-2.79000f,3.00147f,0.79200f,1.30000f,0.11507f,1.27400f,-0.00000f,CastleHallLayer.CameraDecorLayer);
            } else {
                Box(host,"Camera_ClerksPanelling",-0.00750f,3.26825f,0.14900f,8.32000f,0.13850f,2.64500f,-0.00000f,CastleHallLayer.CameraDecorLayer);
                Box(host,"Camera_HallMark",0.63000f,3.16147f,0.80900f,1.30000f,0.11507f,1.27400f,-0.00000f,CastleHallLayer.CameraDecorLayer);
                Box(host,"Camera_CountingRunner",0.31000f,0.46000f,0.07900f,1.25000f,2.84000f,0.01550f,-0.00000f,CastleHallLayer.CameraDecorLayer);
            }
            if(north)Box(host,"GuildFlags",-.375f,-.02f,-.040f,6.85f,6.28f,.097f,0f);
            if(models==null || models.Length!=4 || material==null) return room;
            int start=north?0:2;
            for(int i=0;i<2;i++) if(models[start+i]!=null){
                var frame=new GameObject("Artwork_Coordinate_Check_"+i).transform;frame.SetParent(host,false);
                frame.localRotation=calibrated!=null && calibrated.Length==4?calibrated[start+i]:Quaternion.identity;
                var g=Instantiate(models[start+i],frame,false);room._art[i]=g;
                foreach(var r in g.GetComponentsInChildren<MeshRenderer>(true)){r.gameObject.layer=Layers.Static;r.sharedMaterial=material;r.receiveShadows=true;r.shadowCastingMode=i==0?ShadowCastingMode.On:ShadowCastingMode.Off;}
            }
            room.SetLod(0);return room;
        }
        static void Box(Transform parent,string name,float x,float z,float bottom,float w,float d,float h,float yaw,int layer=Layers.Static)
        {
            var t=new GameObject("VenueSolid_"+name).transform;t.SetParent(parent,false);t.gameObject.layer=layer;
            t.localPosition=new Vector3(x,bottom+h*.5f,z);t.localRotation=Quaternion.Euler(0f,yaw,0f);
            t.gameObject.AddComponent<BoxCollider>().size=new Vector3(w,h,d);
        }
        public void SetLod(int l){if(_lod==l)return;_lod=l;for(int i=0;i<2;i++)if(_art[i]!=null)_art[i].SetActive(i==l);}
    }
}
