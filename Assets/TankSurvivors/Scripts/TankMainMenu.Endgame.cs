using UnityEngine;
using static TankSurvivors.TankGui;
using UnityEngine.SceneManagement;
namespace TankSurvivors {
 public sealed partial class TankMainMenu {
    private int longPage,difficulty,catalogTab,leaf,mode;
    private bool endlessAvailable;
    private bool refundConfirm;
    private string crewAddress="127.0.0.1";
    private float burstUntil,repairUntil;
    static string Loc(string ko,string en)=>TankGui.Ko?ko:en;
    private static string Loc((string ko, string en) label) => Loc(label.ko, label.en);
    private static readonly (string ko, string en)[] Pages =
    {
        ("특수 작전", "Operations"),
        ("숙련도 · 외형", "Tank workshop"),
        ("업적 · 도감", "Records"),
    };
    private static readonly (string ko, string en)[] ModeDetails =
    {
        ("캠페인 경로와 체크포인트를 사용합니다.", "Campaign routes and checkpoints"),
        ("시간 제한 없음 · 180초마다 보스 출현", "No time limit · a boss every 180 seconds"),
        ("강화 보스 5대 격파 · 호위 적 최대 2대", "Defeat five empowered bosses · two escorts maximum"),
        ("한국 날짜 기준 공통 시드 · 지정 전차 · 보스 2대", "Korean date seed · fixed tank · defeat two bosses"),
        ("LAN 공동 작전 · 차장과 지원 포수가 보스 3대 격파", "LAN crew · commander and support gunner defeat three bosses"),
    };
    private static readonly (string ko, string en)[] Difficulties =
    {
        ("보통", "Normal"),
        ("하드", "Hard"),
        ("지옥", "Hell"),
    };
    private static readonly (string ko, string en)[] Cosmetics = { ("도색", "Paint"), ("데칼", "Decal"), ("장식", "Ornament"), ("주행 효과", "Track FX") };
    private static readonly (string ko, string en)[] CatalogTabs = { ("업적 50", "50 achievements"), ("적", "Enemies"), ("보스", "Bosses"), ("카드", "Cards"), ("진화", "Evolutions"), ("맵", "Maps") };
    private static readonly string[] CosmeticKeys = { "paint", "mark", "ornament", "trail" };
    private static readonly string[][] CosmeticStyles = { new[]{"Factory","Sage","Steel"}, new[]{"—","★","VII"}, new[]{"—","Antenna","Twin aerial"}, new[]{"Terrain","Amber","Ice"} };
    static readonly string[] Models={"Toramaru","Crusader","Purge No.1"};
    static readonly string[] ModeKO={"캠페인","무한 생존","보스 러시","일일 도전","2인 협동"};
    static readonly string[] ModeEN={"Campaign","Endless","Boss rush","Daily","Two-player crew"};
    bool Btn(float x,float y,float w,string value)=>ActionButton(new Rect(x,y,w,36),value,Panel,centerButton);
    void Note(float x,float y,float w,string value)=>Label(new Rect(x,y,w,30),value,caption,Ink);
    private void DrawLongMenu(Color accent){
        if(longPage==4){CrewStation();return;}
        for(int i=0;i<3;i++)if(Btn(46+i*210,88,198,Loc(Pages[i]))){longPage=i+1;leaf=0;}
        if(Btn(800,88,150,Loc("메인 메뉴","Main menu"))){longPage=0;return;}
        if(longPage==1){
            for (int i=0; i<ModeKO.Length; i++)
            {
                string name = (TankGui.Ko ? ModeKO : ModeEN)[i];
                if (i == (int)TankEndgame.Mode.Endless && !endlessAvailable) name += Loc(" · 잠김", " · Locked");
                if (Btn(46,152+i*54,230,(mode==i?"●  ":"")+name)) mode=i;
            }
            if (mode == (int)TankEndgame.Mode.Endless && !endlessAvailable)
            {
                Note(315,155,635,Loc("캠페인 마지막 스테이지를 클리어하면 열립니다.", "Clear the final campaign stage to unlock Endless."));
                return;
            }
            Note(315,155,635,Loc(ModeDetails[mode]));
            int daily=mode==3 ? TankEndgame.DailySeed : 0;
            if(mode!=3){
                if(Btn(315,204,300,Loc("전차   ","Tank   ")+Models[selection]))Select(selection+1);
                if(Btn(625,204,325,Loc("난이도   ","Difficulty   ")+Loc(Difficulties[difficulty])))difficulty=(difficulty+1)%3;
            }else Note(315,204,635,daily+"   ·   "+Models[daily%3]+"   ·   "+Loc("하드 / 영구 강화 미적용","Hard / no permanent buffs"));
            if(mode==4){
                Note(315,272,635,Loc("지원 포수는 차장 PC의 LAN IPv4 주소를 입력하세요.","Gunner enters the commander's LAN IPv4 address."));
                crewAddress=GUI.TextField(new Rect(315,312,290,38),crewAddress,48);
                if(Btn(620,312,330,Loc("지원 포수로 연결","Join as gunner")) && TankCrewLink.Open(false,crewAddress))longPage=4;
                Note(315,365,635,TankCrewLink.Error);
            }
            if(Btn(315,453,635,mode==4?Loc("차장으로 작전 개설","Host operation"):Loc("작전 개시","Deploy")))
                StartOperation(daily);
        }else if(longPage==2){
            if(Btn(46,160,310,Models[selection]+"   ›"))Select(selection+1);
            int level=TankEndgame.Level(selection);
            Note(46,215,890,Loc("전차 숙련도  Lv.","Tank mastery  Lv.")+level+"   ·   "+TankEndgame.XP(selection)+" XP");
            Note(46,250,905,Loc("일반 격파 +2 XP · 보스 +25 XP · 100 XP마다 숙련 레벨 상승","Regular kill +2 XP · boss +25 XP · 100 XP per level"));
            for(int i=0;i<4;i++){string k=CosmeticKeys[i]+selection;int n=TankEndgame.Get(k);
                if(Btn(46+(i%2)*445,320+(i/2)*62,420,Loc(Cosmetics[i])+"   "+CosmeticStyles[i][n])){TankEndgame.Put(k,(n+1)%(level>=4?3:level>=1?2:1));PlayerPrefs.Save();RefreshCrewPreview();}
            }
            Note(46,480,900,Loc("숙련 Lv.1과 Lv.4에 전차별 외형 세트가 열립니다.","Tank-specific style sets unlock at mastery levels 1 and 4."));
        }else{
            for(int i=0;i<6;i++)if(Btn(46+i*151,150,144,Loc(CatalogTabs[i]))){catalogTab=i;leaf=0;}
            string[] entries=catalogTab==0?null:TankSurvivalGame.Catalog(catalogTab-1);
            int count=entries==null?50:entries.Length;
            for(int i=0;i<12 && leaf*12+i<count;i++){
                int ix=leaf*12+i;string label;
                if(entries==null){int m=ix/5,goal=TankEndgame.Targets[m][ix%5],v=TankEndgame.Get("m"+m);label=(v>=goal?"✓ ":"· ")+TankEndgame.Metrics[m]+"  "+Mathf.Min(v,goal)+"/"+goal;if(m==6){string id=TankEndgame.BuildGoals[ix%5];label=(TankEndgame.Get("build."+id)>0?"✓ ":"· ")+id+Loc(" 빌드 완성"," build complete");}}
                else label=TankEndgame.Get("seen."+entries[ix])>0?"✓ "+entries[ix].Split('.')[1]:"—  "+Loc("미발견","Undiscovered");
                Note(50+(i%2)*455,210+(i/2)*48,445,label);
            }
            if(Btn(260,540,140,"◀"))leaf=Mathf.Max(0,leaf-1);Note(465,545,100,(leaf+1)+" / "+((count+11)/12));if(Btn(590,540,140,"▶"))leaf=Mathf.Min((count-1)/12,leaf+1);
        }
    }
    private void StartOperation(int daily)
    {
        if (loading || (mode == (int)TankEndgame.Mode.Endless && !TankMeta.EndlessUnlocked)) return;
        if (mode == 0) { RequestNewCampaign(); return; }
        if (mode == 4 && !TankCrewLink.Open(true,"")) return;
        TankEndgame.Current = (TankEndgame.Mode)mode;
        TankEndgame.Difficulty = mode == 3 ? 1 : difficulty;
        TankEndgame.Seed = mode == 3 ? daily : 0;
        TankLoadout.Selection = mode == 3 ? daily % 3 : selection;
        loading = true;
        TankCampaign.ClearProgress();
        SceneManager.LoadScene(mode == 3 && daily % 2 == 0 ? TankCampaign.WinterScene : battleScene);
    }

    void RefreshCrewPreview(){
        var model=selection==0?toramaruModel:selection==1?hifumiModel:cherinoModel;
        if(!model)return;
        var template=selection==0?previewPrefab.gameObject:selection==1?hifumiPreviewPrefab:cherinoPreviewPrefab;
        var fresh=Instantiate(template,previewTurntable,false);Destroy(model);
        if(selection==0)toramaruModel=fresh;else if(selection==1)hifumiModel=fresh;else cherinoModel=fresh;
        TankEndgame.Style(fresh.transform,selection);Select(selection);
    }
    void CrewStation(){
        var v=TankCrewLink.View;var radar=new Rect(48,120,530,470);Fill(radar,Panel);
        Vector2 center=radar.center;
        if(v!=null){for(int i=0;i<v.dx.Length;i++){var pos=center+new Vector2(v.dx[i],-v.dz[i])*3;
            if(radar.Contains(pos))Fill(new Rect(pos.x-4,pos.y-4,8,8),new Color(1,.42f,.25f));}}
        Fill(new Rect(center.x-5,center.y-5,10,10),WtGreenText);
        if(radar.Contains(Event.current.mousePosition)){
            var p=Event.current.mousePosition-center;
            TankCrewLink.Aim=Mathf.Atan2(p.x,-p.y)*Mathf.Rad2Deg;
            if(Event.current.type==EventType.MouseDown && Event.current.button==0){burstUntil=Time.unscaledTime+.4f;Event.current.Use();}
        }
        TankCrewLink.Fire=Time.unscaledTime<burstUntil;TankCrewLink.Repair=Time.unscaledTime<repairUntil;
        Note(610,162,350,TankCrewLink.Connected?Loc("지원 포수 연결됨","Gunner online"):Loc("차장 연결 대기","Waiting for host"));
        if(v!=null){Note(610,222,350,"HP "+v.hp+"   ·   P2 "+v.gun+"   ·   "+v.wave+"/3");
            Note(610,275,350,v.done?Loc("작전 완료 · 메달 ","Cleared · medals ")+v.prize:Loc("레이더의 적 방향 클릭 · 지원 사격","Click an enemy bearing to fire"));
            if(Btn(610,335,330,Loc("차장 부활 / 야전 수리","Revive commander / repair")))repairUntil=Time.unscaledTime+.55f;}
        if(Btn(610,505,330,Loc("연결 종료","Disconnect"))){TankCrewLink.Close();longPage=1;}
    }
 }
}