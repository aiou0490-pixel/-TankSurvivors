using System;
using UnityEngine;
namespace TankSurvivors {
 internal static class TankEndgame {
    internal enum Mode { Campaign, Endless, Rush, Daily, Crew }
    internal static Mode Current;
    internal static int Difficulty, Seed;
    internal static bool Special => Current!=Mode.Campaign;
    internal static int DailySeed
    {
        get { var day = DateTime.UtcNow.AddHours(9); return day.Year * 10000 + day.Month * 100 + day.Day; }
    }
    internal static void Reset(){ Current=Mode.Campaign;Difficulty=Seed=0; }
    const string Prefix="TankSurvivors.Long.";
    internal static int Get(string key)=>PlayerPrefs.GetInt(Prefix+key);
    internal static void Put(string key,int n)=>PlayerPrefs.SetInt(Prefix+key,n);
    internal static void Discover(string key){if(Get("seen."+key)==0)Put("seen."+key,1);}
    internal static int XP(int model)=>Get("xp"+model);
    internal static int Level(int model)=>Mathf.Min(10,XP(model)/100);
    internal static void AddXP(int n){int m=TankLoadout.Selection;Put("xp"+m,XP(m)+n);}
    internal static readonly string[] Metrics={"누적 격파","보스 격파","무피격 연속 격파","최고 콤보","단일 전투 회복","강화 선택","진화 획득","무한 생존 시간(초)","보스 러시 연속 격파","전차 숙련 레벨"};
    internal static readonly int[][] Targets={new[]{1,25,100,500,1500},new[]{1,3,10,25,50},new[]{3,6,10,15,25},new[]{2,4,6,9,12},new[]{10,30,60,100,200},new[]{1,5,20,50,100},new[]{1,2,4,8,15},new[]{60,180,360,600,900},new[]{1,2,3,4,5},new[]{1,2,4,7,10}};
    internal static readonly string[] BuildGoals={"Railgun","Cluster","Autocannon","Juggernaut","Dynamo"};
    internal static void BuildAchievement(string id){if(Array.IndexOf(BuildGoals,id)<0 || Get("build."+id)>0)return;Put("build."+id,1);TankMeta.Award(2);}
    internal static void Metric(int i,int value,bool add=false){var k="m"+i;int old=Get(k);int v=add?old+value:Mathf.Max(old,value);if(v==old)return;Put(k,v);foreach(int threshold in Targets[i])if(old<threshold && v>=threshold)TankMeta.Award(2);}
    internal static void Style(Transform model,int index){
        int paint=Get("paint"+index), emblem=Get("mark"+index);
        if(paint>0){
            var props=new MaterialPropertyBlock();
            var tint=paint==1?new Color(.52f,.65f,.58f):new Color(.66f,.73f,.87f);
            foreach(var renderer in model.GetComponentsInChildren<Renderer>()){
                if(renderer is not MeshRenderer && renderer is not SkinnedMeshRenderer)continue;
                var mats=renderer.sharedMaterials;
                for(int i=0;i<mats.Length;i++){var mat=mats[i];if(!mat||!mat.HasProperty("_BaseColor"))continue;
                    renderer.GetPropertyBlock(props,i);props.SetColor("_BaseColor",mat.GetColor("_BaseColor")*tint);renderer.SetPropertyBlock(props,i);props.Clear();}
            }
        }
        int decoration=Get("ornament"+index);
        for(int i=0;i<decoration;i++){
            var rod=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var solid=rod.GetComponent<Collider>();solid.enabled=false;UnityEngine.Object.Destroy(solid);
            rod.name="Radio aerial";rod.transform.SetParent(model,false);
            rod.transform.localPosition=new Vector3(i==0?-.61f:.61f,1.48f,-.82f);
            rod.transform.localScale=new Vector3(.025f,.52f,.025f);
        }
        if(emblem>0){var badge=new GameObject("Crew insignia");badge.transform.SetParent(model,false);
            badge.transform.localPosition=new Vector3(0,1.04f,1.05f);badge.transform.localScale=Vector3.one*.16f;
            var mark=badge.AddComponent<TextMesh>();mark.anchor=TextAnchor.MiddleCenter;mark.fontSize=40;mark.characterSize=.25f;mark.text=emblem==1?"★":"VII";mark.color=Color.white;badge.transform.localRotation=Quaternion.Euler(55,180,0);}
    }
 }
}