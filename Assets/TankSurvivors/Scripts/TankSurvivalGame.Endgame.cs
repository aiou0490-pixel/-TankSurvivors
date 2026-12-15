using UnityEngine;
namespace TankSurvivors {
 public sealed partial class TankSurvivalGame {
    private int specialWave,specialBossKills,unhitKills,gunHP,crewPrize;
    private int bestEndlessSecond;
    private float nextSpecialBoss,gunReady,repairReady,nextSnapshot;
    private bool crewDown;
    private TankCrewLink.Frame snapshot;
    private void ResetEndgame(){
        specialWave=specialBossKills=unhitKills=crewPrize=0;gunHP=100;gunReady=repairReady=nextSnapshot=0;crewDown=false;
        nextSpecialBoss=TankEndgame.Current==TankEndgame.Mode.Endless?180:8;
        bestEndlessSecond = TankEndgame.Current == TankEndgame.Mode.Endless ? TankEndgame.Get("m7") : 0;
        if(trainingRange!=null)return;
        TankEndgame.Discover("Map."+gameObject.scene.name);
        if(TankEndgame.Current==TankEndgame.Mode.Daily)Random.InitState(TankEndgame.Seed);
    }
    private void SpecialBoss(){
        // Wait for the previous boss's death animation and rewards before starting another wave.
        if (activeBoss != null || specialWave > specialBossKills || elapsed < nextSpecialBoss) return;
        var kind=(specialWave%2==0 && pmcBossPrefab || !helicopterBossPrefab)?BossKind.Pmc:BossKind.Helicopter;
        var prefab=kind==BossKind.Pmc?pmcBossPrefab:helicopterBossPrefab;
        if(!prefab || !SpawnBoss(kind,prefab))return;
        specialWave++;
        activeBoss.Health=activeBoss.MaxHealth*=1+specialWave*.13f+(TankEndgame.Current==TankEndgame.Mode.Rush?.6f:0)+TankEndgame.Difficulty*.25f;
        nextSpecialBoss=TankEndgame.Current==TankEndgame.Mode.Endless?(specialWave+1)*180:float.PositiveInfinity;
    }
    private void LongKill(Unit unit){
        if(trainingRange!=null)return;
        TankEndgame.Metric(0,1,true);TankEndgame.Metric(2,++unhitKills);TankEndgame.Metric(3,chain);
        bool boss=unit.Boss!=BossKind.None;
        TankEndgame.AddXP(boss?25:2);
        TankEndgame.Metric(9,TankEndgame.Level(TankLoadout.Selection));
        if(!boss)return;
        if (TankEndgame.Special) specialBossKills++;
        TankEndgame.Metric(1,1,true);
        if(TankEndgame.Current==TankEndgame.Mode.Rush)TankEndgame.Metric(8,specialWave);
        if(TankEndgame.Special && TankEndgame.Current!=TankEndgame.Mode.Endless) nextSpecialBoss=elapsed+7;
    }
    private int crewRevivedFrame = -1;
    private void CrewTick(){
        if(!TankCrewLink.Active || !TankCrewLink.Host)return;
        if (Time.unscaledTime >= nextSnapshot)
        {
            nextSnapshot = Time.unscaledTime + .1f;
            int count = Mathf.Min(enemies.Count, 60);
            snapshot ??= new TankCrewLink.Frame();
            if (snapshot.dx == null || snapshot.dx.Length != count)
            {
                snapshot.dx = new float[count];
                snapshot.dz = new float[count];
            }
            snapshot.hp = health;
            snapshot.gun = gunHP;
            snapshot.wave = specialBossKills;
            snapshot.down = crewDown;
            snapshot.done = stageCleared;
            snapshot.prize = crewPrize;
            var origin = tank.position;
            for (int i = 0; i < count; i++)
            {
                var offset = enemies[i].Body.position - origin;
                snapshot.dx[i] = offset.x;
                snapshot.dz[i] = offset.z;
            }
        }
        TankCrewLink.Poll(snapshot);
        if(!TankCrewLink.Connected || paused || FieldOpen || upgrades>0 || stageCleared)return;
        if(gunHP<=0 && health>0 && Pressed(KeyCode.E)){crewRevivedFrame=Time.frameCount;gunHP=60;PushEvent(L("지원 포수 복귀","Gunner revived"));}
        if(crewDown && gunHP>0 && TankCrewLink.Repair){crewDown=false;health=MaxHealth/2;tank.gameObject.SetActive(true);safeUntil=elapsed+3;TankEndgame.AddXP(5);}
        if(health<=0 || gunHP<=0)return;
        if(TankCrewLink.Fire && elapsed>=gunReady){
            gunReady=elapsed+.75f;var dir=Quaternion.Euler(0,TankCrewLink.Aim,0)*Vector3.forward;
            FireShell(tank.position+Vector3.up*1.2f+dir*2,dir,false);
        }
        if(TankCrewLink.Repair && elapsed>=repairReady && health<MaxHealth){repairReady=elapsed+18;Heal(12);}
    }
 }
}