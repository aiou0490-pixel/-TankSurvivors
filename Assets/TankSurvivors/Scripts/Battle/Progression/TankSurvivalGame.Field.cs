using UnityEngine;
using System.Collections.Generic;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        internal const int OperationCount = (int)Operation.Count;
        private enum Encounter { None, Rescue, Courier, Cache, Repair }
        private Transform quay;
        private Transform bayReady,bayBusy,dispatchLamp;
        private bool AtBay {
            get {
                if (!quay || !tank || !shopOpen) return false;
                var p=quay.InverseTransformPoint(tank.position);
                return Mathf.Abs(p.x-6.92f)<2.2f && Mathf.Abs(p.z-4f)<2.1f && Mathf.Abs(driveSpeed)<1f;
            }
        }
        private bool InboundCargo => quay && elapsed>=28 && elapsed<45 && !landed;
        private void SetupQuay()
        {
            shopPoint=quay.TransformPoint(new Vector3(6.92f,0,4));
            bayReady=Tile(quay,new(6.92f,3.4f,6.4f),new(1.4f,.15f,.15f),Color.green);
            bayBusy=Tile(quay,new(6.92f,3.2f,6.4f),new(1.4f,.15f,.15f),AmberField);
            dispatchLamp=Tile(quay,new(0,7.2f,4),new(.6f,.65f,.6f),Teal);
            UpdateQuayLights();
        }
        private void UpdateQuayLights()
        {
            if (!bayReady) return;
            bayReady.gameObject.SetActive(shopOpen && !FieldOpen);
            bayBusy.gameObject.SetActive(fieldPanel==FieldPanel.Workshop);
            dispatchLamp.gameObject.SetActive(InboundCargo && Mathf.Repeat(elapsed,1)<.7f);
        }
        private bool InWorkshopRange => shopOpen && (quay ? AtBay : Reached(shopPoint, 4f));
        private enum FieldPanel { Closed, Supply, Workshop }
        private FieldPanel fieldPanel;
        private bool FieldOpen => fieldPanel != FieldPanel.Closed;
        private Encounter encounter, previousEvent;
        private Transform fieldRoot, eventObject, missionObject, escortTruck, ally, workshop;
        private readonly List<Vector3> reserved = new();
        private readonly Queue<Vector3> convoyTrail = new();
        private System.Random fieldRandom;
        private Vector3 missionPoint, shopPoint, lastTrail, courierHeading;
        private float nextEvent, eventEnd, eventHeld, allyEnd, allyTick, courierHealth, turnAt;
        private float missionHeld, missionDeadline, reinforcementAt, nextWorkshop, scanUntil;
        private const float RecordRadius = 3.5f;
        private int missionProgress;
        private float recordNoticeUntil;
        private bool shopOpen, missionDone, escortHeld;
        private const float RescueDuration = 4f, RescueGrace = 1.25f, RescueDecayRate = .75f;
        private const float EventRescueDuration = 3f;
        private float rescueGraceLeft, eventRescueGraceLeft;
        private bool rescueInRange, eventRescueInRange;
        private bool MissionPending => operation >= Operation.Escort && operation < Operation.Count && !missionDone;
        private bool MissionMarked => MissionPending && operation != Operation.Survival;
        private static readonly Color Teal = new(.12f,.87f,.81f), AmberField = new(1f,.59f,.08f), DarkField = new(.09f,.15f,.18f);
        private static float GroundDistance(Vector3 a,Vector3 b) => Flat(a-b).magnitude;
        private static Vector3 OnFloor(Vector3 p) { p.y = TankBattlefield.HeightAt(p); return p; }
        private bool Reached(Vector3 p,float radius) => GroundDistance(tank.position,p) <= radius &&
            !TankBattlefield.LineBlocked(tank.position+Vector3.up,p+Vector3.up);

        private Transform FieldNode(string label,Vector3 p)
        {
            var root = new GameObject(label).transform;
            root.SetParent(fieldRoot,false);
            root.position = p;
            return root;
        }
        private static Transform Tile(Transform parent, Vector3 at, Vector3 size, Color tint)
            => Block(parent,"Panel",PrimitiveType.Cube,at,size,tint);
        [SerializeField] private GameObject districtTruckPrefab;
        [SerializeField] private Material districtTruckLivery;

        private Transform FieldTruck(Vector3 p,Color color,string title)
        {
            var root = FieldNode(title,p);
            if (districtTruckPrefab)
            {
                var model = Instantiate(districtTruckPrefab, root, false);
                var paint = new MaterialPropertyBlock();
                paint.SetColor("_BaseColor", color);
                foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
                {
                    var materials = renderer.sharedMaterials;
                    for (int slot = 0; slot < materials.Length; slot++)
                        if (materials[slot] == districtTruckLivery) renderer.SetPropertyBlock(paint, slot);
                }
                return root;
            }
            Tile(root,new(0,.51f,0),new(1.8f,.38f,3.6f),DarkField);
            Tile(root,new(0,1f,1.04f),new(1.76f,1.1f,1.25f),color);
            Tile(root,new(0,1.23f,1.68f),new(1.52f,.45f,.06f),DarkField);
            Tile(root,new(0,1f,-.73f),new(1.85f,.84f,2.12f),color);
            for (int s=-1; s<=1; s+=2)
            {
                Tile(root,new(.61f*s,.78f,1.71f),new(.35f,.18f,.09f),Color.white);
                Tile(root,new(0,1.44f,-.73f+.6f*s),new(1.9f,.07f,.18f),DarkField);
                for (int z=-1; z<=1; z+=2)
                    Block(root,"Wheel",PrimitiveType.Cylinder,new Vector3(s*.92f,.39f,z*1.08f),new Vector3(.78f,.16f,.78f),Color.black).localRotation=Quaternion.Euler(0,0,90);
            }
            return root;
        }
        private Transform Beacon(Vector3 point,Color color,string name, bool record = false)
        {
            var root = FieldNode(name,point);
            Tile(root,new(0,.45f,0),new(1.35f,.9f,1.2f),DarkField);
            Tile(root,new(0,.94f,0),new(1.42f,.15f,1.25f),color);
            Tile(root,new(0,1.5f,0),new(.1f,2.7f,.1f),color);
            var flag = Tile(root,new(.47f,2.65f,0),new(.93f,.53f,.08f),color).GetComponent<Renderer>();
            if (record)
            {
                var ring = CreateStrikeWarning("Record collection radius");
                ring.transform.SetParent(root, true);
                ring.sharedMaterial = flag.sharedMaterial;
                var tint = new MaterialPropertyBlock();
                flag.GetPropertyBlock(tint);
                ring.SetPropertyBlock(tint);
                ShowStrikeWarning(ring, point, RecordRadius);
                return root;
            }
            for(int i=0;i<8;i++)
            {
                var rot=Quaternion.Euler(0,i*45f,0);
                var pointOnRing=OnFloor(point+rot*Vector3.forward*2.7f);
                Tile(root,pointOnRing-point+Vector3.up*.045f,new(1.26f,.08f,.18f),color).localRotation=rot;
            }
            return root;
        }
        private static void RemoveField(ref Transform obj)
        {
            if (obj) { obj.gameObject.SetActive(false); Destroy(obj.gameObject); }
            obj=null;
        }

        // Field placement uses its own stream so card rolls cannot change the next destination.
        private Vector3 FieldSpot(Vector3 origin,float near,float far)
        {
            var state=Random.state;
            try
            {
                Random.InitState(fieldRandom.Next());
                if (FindOpenSpot(origin,near,far,reserved,9,out var point) ||
                    FindOpenSpot(origin,7,25,reserved,4,out point) ||
                    FindOpenSpot(origin,3,12,reserved,0,out point)) return point;
                return OnFloor(origin);
            }
            finally { Random.state=state; }
        }

        private void BuildField()
        {
            if (trainingRange != null || campaignStage < 0) return;
            fieldRoot = new GameObject("Field operations").transform;
            fieldRoot.SetParent(transform,false);
            fieldRandom = new System.Random(stageSeed ^ 4721);
            reserved.Add(Vector3.zero);
            foreach(var beacon in uplinks) reserved.Add(beacon.position);
            if (depotRoot) reserved.Add(depotRoot.position);
            if (relayObjective) reserved.Add(relayObjective.transform.position);
            quay = GameObject.Find("Quay 07 Workshop")?.transform;
            if (quay) { reserved.Add(quay.position); reserved.Add(quay.TransformPoint(new Vector3(6.92f,0,7))); }
            BuildRegion();
            if (quay) { SetupQuay(); return; }
            shopPoint = FieldSpot(Vector3.zero,16,34);
            reserved.Add(shopPoint);
            workshop = FieldTruck(shopPoint, new Color(.25f,.73f,.39f),"Field workshop");
            Tile(workshop,new(0,1.48f,-.74f),new(1.22f,.09f,.29f),Color.white);
            Tile(workshop,new(0,1.5f,-.74f),new(.29f,.09f,1.22f),Color.white);
        }
        private void ResetField()
        {
            if (!fieldRoot) return;
            fieldRandom=new System.Random(stageSeed ^ 9201);
            encounter=previousEvent=Encounter.None;
            fieldPanel=FieldPanel.Closed;
            nextEvent=fieldRandom.Next(45,76);
            eventHeld=allyTick=allyEnd=scanUntil=missionHeld=0;
            nextWorkshop=22;
            fieldStatusAt=0;
            shopOpen=missionDone=escortHeld=rescueInRange=false;
            rescueGraceLeft = eventRescueGraceLeft = 0f;
            eventRescueInRange = false;
            if (workshop) workshop.gameObject.SetActive(false);
            missionProgress=0;
            recordNoticeUntil=0f;
            missionDeadline=operation==Operation.Escape ? 45 : 120;
            reinforcementAt=30;
            convoyTrail.Clear();
            RemoveField(ref eventObject);
            RemoveField(ref missionObject);
            RemoveField(ref escortTruck);
            RemoveField(ref ally);
            ResetRegion();
            streetNavigation?.UpdateTarget(Vector3.zero);
            if (MissionMarked) SetMissionPoint(Vector3.zero);
            if (operation==Operation.Escort)
            {
                lastTrail=OnFloor(Vector3.zero);
                escortTruck=FieldTruck(lastTrail,Teal,"Escort");
                var behind = OnFloor(lastTrail - tank.forward * 4f);
                if (!TankBattlefield.CoverAt(behind, 1.3f) && ClearTruckPath(lastTrail, behind))
                    escortTruck.position = behind;
                convoyTrail.Enqueue(lastTrail);
            }
        }

        private static bool ClearTruckPath(Vector3 from, Vector3 to)
        {
            var path = Flat(to - from);
            return path.sqrMagnitude < .01f || !Physics.SphereCast(from + Vector3.up, .9f, path.normalized,
                out _, path.magnitude, 1 << TankBattlefield.CoverLayer, QueryTriggerInteraction.Ignore);
        }

        private void ToggleEscortHold()
        {
            escortHeld = !escortHeld;
            if (!escortHeld && convoyTrail.Count > 1)
            {
                // Rejoin at the furthest visible waypoint, keeping the trail around blind corners.
                var trail = convoyTrail.ToArray();
                for (int i = trail.Length - 1; i > 0; i--)
                {
                    if (!ClearTruckPath(escortTruck.position, trail[i])) continue;
                    for (int j = 0; j < i; j++) convoyTrail.Dequeue();
                    break;
                }
            }
            PushEvent(escortHeld ? L("수송차 정차", "Truck holding") : L("수송차 추종 재개", "Truck following"));
        }

        private void SetMissionPoint(Vector3 origin)
        {
            RemoveField(ref missionObject);
            missionPoint=FieldSpot(origin,operation==Operation.Escape ? 40:25,61);
            missionObject=operation==Operation.Rescue ? FieldTruck(missionPoint,Teal,"Stranded crew")
                : Beacon(missionPoint,Teal,"Mission", operation == Operation.Collect);
        }
        private string MissionText()
        {
            int left=Mathf.Max(0,Mathf.CeilToInt(missionDeadline-elapsed));
            int meters=Mathf.RoundToInt(GroundDistance(tank.position,missionPoint));
            return operation switch
            {
                Operation.Escort => L($"M · 차량 도착까지 {GroundDistance(escortTruck.position,missionPoint):0}m", $"M · Truck to goal {GroundDistance(escortTruck.position,missionPoint):0}m")
                    + $"  [{TankBindings.KeyName(TankAction.MissionCommand)}] " + (escortHeld ? L("정차 중 · 추종 재개","Holding · resume") : L("추종 중 · 정차","Following · hold")),
                Operation.Escape => L($"M · 탈출 {meters}m  /  {left}초",$"M · Evacuate {meters}m / {left}s"),
                Operation.Rescue => L($"M · 구조 {meters}m  /  {missionHeld:0.0}초 / 4초",$"M · Rescue {meters}m / {missionHeld:0.0}s / 4s")
                    + RescueHoldLabel(rescueInRange, missionHeld, rescueGraceLeft),
                Operation.Collect => L($"M · 기록 회수 {missionProgress}/3  ·  {meters}m",$"M · Archives {missionProgress}/3 · {meters}m"),
                _ => L($"증원 부대 저지 · {left}초 생존",$"Hold out for {left}s")
            };
        }
        private static string RescueHoldLabel(bool inRange, float progress, float graceLeft) =>
            inRange || progress <= 0f ? "" : graceLeft > 0f ? L(" · 진행 유지", " · held") : L(" · 진행 감소", " · decaying");

        private static bool AdvanceRescue(bool inRange, float dt, float duration, ref float progress, ref float graceLeft)
        {
            if (inRange)
            {
                graceLeft = RescueGrace;
                progress = Mathf.Min(duration, progress + dt);
                return progress >= duration;
            }
            float decayTime = Mathf.Max(0f, dt - graceLeft);
            graceLeft = Mathf.Max(0f, graceLeft - dt);
            progress = Mathf.MoveTowards(progress, 0f, decayTime * RescueDecayRate);
            return false;
        }

        private void TickMission(float dt)
        {
            if (!MissionPending) return;
            switch (operation)
            {
                case Operation.Escort:
                    if (GroundDistance(tank.position,lastTrail) > 1f)
                    {
                        lastTrail=OnFloor(tank.position);
                        convoyTrail.Enqueue(lastTrail);
                    }
                    if (TankBindings.Pressed(TankAction.MissionCommand)) ToggleEscortHold();
                    if (escortHeld) return;
                    if (convoyTrail.Count > 0 && (convoyTrail.Count > 3 || GroundDistance(escortTruck.position,tank.position) > 5f || Reached(missionPoint,5f)))
                    {
                        var next=convoyTrail.Peek();
                        var dir=Flat(next-escortTruck.position);
                        if (dir.sqrMagnitude>.01f) escortTruck.rotation=Quaternion.LookRotation(dir);
                        escortTruck.position=OnFloor(Vector3.MoveTowards(escortTruck.position,next,dt*12));
                        if (GroundDistance(next,escortTruck.position)<.18f) convoyTrail.Dequeue();
                    }
                    if (!Reached(missionPoint,5) || GroundDistance(escortTruck.position,missionPoint)>6) return;
                    break;
                case Operation.Escape:
                    if (elapsed>=missionDeadline)
                    {
                        missionDeadline=elapsed+45;
                        SetMissionPoint(tank.position);
                        PushEvent(L("탈출 경로 변경 · 45초","New exit · 45s"));
                        return;
                    }
                    if (!Reached(missionPoint,4)) return;
                    break;
                case Operation.Rescue:
                    rescueInRange = Reached(missionPoint,5f);
                    if (!AdvanceRescue(rescueInRange, dt, RescueDuration, ref missionHeld, ref rescueGraceLeft)) return;
                    Recruit(missionPoint);
                    break;
                case Operation.Collect:
                    if (!Reached(missionPoint,RecordRadius)) return;
                    missionProgress++;
                    recordNoticeUntil = elapsed + 1.8f;
                    if (missionProgress < 3) { SetMissionPoint(tank.position); sound?.Play(TankAudio.Sound.Coin); return; }
                    break;
                case Operation.Survival:
                    if (elapsed < missionDeadline)
                    {
                        if (elapsed >= reinforcementAt) { reinforcementAt+=30; SpawnEnemy(); SpawnEnemy(); }
                        return;
                    }
                    break;
            }
            missionDone=true;
            AwardGold(6);
            RemoveField(ref missionObject);
            RemoveField(ref escortTruck);
            PushEvent(L("임무 완료 · 골드 +6","Mission complete · +6 G"));
            sound?.Play(TankAudio.Sound.LevelUp,.6f);
        }

        private void Recruit(Vector3 p)
        {
            if (!ally) ally=FieldTruck(p,Teal,"Support crew");
            allyEnd=elapsed+40;
            allyTick=elapsed+3;
            PushEvent(L("지원차 합류 · 40초간 정비 지원","Support truck · repairs for 40s"));
        }
        private void TickAlly(float dt)
        {
            if (!ally) return;
            if (elapsed>=allyEnd) { RemoveField(ref ally); return; }
            var p=ally.position;
            var dir=streetNavigation!=null ? streetNavigation.DirectionToPlayer(p,tank.position) : Flat(tank.position-p).normalized;
            float distance=GroundDistance(p,tank.position);
            if (distance>5 && dir.sqrMagnitude>.01f)
            {
                ally.rotation=Quaternion.Slerp(ally.rotation,Quaternion.LookRotation(dir),dt*6);
                var step=TankBattlefield.Drive(p+Vector3.up,dir*dt*11,.85f);
                ally.position=OnFloor(p+step);
            }
            if (elapsed>=allyTick && distance<14)
            {
                int before = health;
                Heal(4);
                allyTick=elapsed+4;
                if (health > before)
                {
                    repairAmount = health - before;
                    repairText = $"+{repairAmount} HP";
                    repairCueAt = elapsed;
                    sound?.Play(TankAudio.Sound.Heal,.26f);
                }
            }
        }

        private void StartEncounter(Encounter kind)
        {
            RemoveField(ref eventObject);
            previousEvent=encounter=kind;
            fieldStatusAt=0;
            eventEnd=elapsed+(kind==Encounter.Courier ? 32 : 38);
            eventHeld = eventRescueGraceLeft = 0f;
            eventRescueInRange = false;
            nextEvent=elapsed+fieldRandom.Next(45,76);
            var p=FieldSpot(tank.position,16,32);
            if (kind==Encounter.Courier)
            {
                eventObject=FieldTruck(p, AmberField,"Gold express");
                courierHeading=Flat(tank.position-p).normalized;
                courierHealth=6+campaignStage*2;
                turnAt=elapsed+2;
            }
            else eventObject=kind==Encounter.Rescue ? FieldTruck(p,Teal,"Rescue") : Beacon(p,AmberField,"Field cache");
            PushEvent(EventTitle());
            sound?.Play(TankAudio.Sound.Warning,.45f);
        }
        private string EventTitle() => encounter switch
        {
            Encounter.Rescue => L("구조 요청 · 3초 대기","Rescue · hold 3s"),
            Encounter.Courier => L("황금 수송차 · 저지","Stop gold truck"),
            Encounter.Cache => L("보급 상자 회수","Collect cache"),
            _ => L("정비소 · 3초 대기","Repair · hold 3s")
        };
        private void EndEncounter(bool won)
        {
            if (won)
            {
                switch (encounter)
                {
                    case Encounter.Courier: AwardGold(18); PushEvent(L("수송차 저지 · 골드 +18","Cargo secured · +18 G")); break;
                    case Encounter.Rescue: Recruit(eventObject.position); break;
                    case Encounter.Cache: OpenField(FieldPanel.Supply); break;
                    case Encounter.Repair: Heal(40); AwardGold(3); PushEvent(L("정비 완료 · 체력 +40 / 골드 +3","Repair · +40 HP / +3 G")); break;
                }
                sound?.Play(TankAudio.Sound.Purchase);
            }
            else PushEvent(L("선택 이벤트 종료","Optional event expired"));
            RemoveField(ref eventObject);
            encounter=Encounter.None;
        }
        private bool InterceptCourier(Vector3 from,Vector3 travel,float limit,int hit)
        {
            if (encounter!=Encounter.Courier || !eventObject ||
                !TankBattlefield.IntersectsTank(from,travel,eventObject.position+Vector3.up,1.6f,out var fraction) || fraction>limit) return false;
            courierHealth-=hit;
            if (courierHealth<=0) EndEncounter(true);
            return true;
        }
        private void TickEvent(float dt)
        {
            if (!eventObject)
            {
                if (elapsed>=nextEvent && activeBoss==null)
                {
                    int kind=fieldRandom.Next(1,5);
                    if (kind==(int)previousEvent) kind=kind%4+1;
                    StartEncounter((Encounter)kind);
                }
                return;
            }
            if (elapsed>=eventEnd) { EndEncounter(false); return; }
            if (encounter==Encounter.Courier)
            {
                var p=eventObject.position;
                if (Reached(p,3.1f)) { EndEncounter(true); return; }
                var ahead=p+courierHeading*3.5f;
                if (elapsed>=turnAt || GroundDistance(ClampToArena(ahead,arenaLimit-3),ahead)>.1f || TankBattlefield.CoverAt(ahead,1.7f))
                {
                    courierHeading=Quaternion.Euler(0,fieldRandom.Next(-65,66),0)*Flat(tank.position-p).normalized;
                    turnAt=elapsed+3f;
                }
                var step=TankBattlefield.Drive(p+Vector3.up,courierHeading*dt*5.2f,.9f);
                eventObject.position=OnFloor(ClampToArena(p+step,arenaLimit-2));
                if (step.sqrMagnitude>.000001f) eventObject.rotation=Quaternion.LookRotation(step);
                else turnAt=0;
                return;
            }
            bool inRange = Reached(eventObject.position, 4f);
            if (encounter == Encounter.Rescue)
            {
                eventRescueInRange = inRange;
                if (AdvanceRescue(inRange, dt, EventRescueDuration, ref eventHeld, ref eventRescueGraceLeft)) EndEncounter(true);
                return;
            }
            eventHeld = inRange ? eventHeld + dt : 0f;
            if (eventHeld>0 && (encounter==Encounter.Cache || eventHeld>=3)) EndEncounter(true);
        }
        private void TickField(float dt)
        {
            if (!fieldRoot) return;
            TickMission(dt);
            TickAlly(dt);
            TickRegion(dt);
            if (health<=0 || FieldOpen) return;
            TickEvent(dt);
            if (FieldOpen) return;
            if (!shopOpen && nextWorkshop > 0 && elapsed>=nextWorkshop)
            {
                shopOpen=true;
                workshopDeal=fieldRandom.Next(3);
                fieldStatusAt=0f;
                if (workshop) workshop.gameObject.SetActive(true);
                PushEvent(quay?L("QUAY 07 · B01 정비 접수 개시","QUAY 07 · Bay B01 open"):L("이동 상점 도착 · $","Workshop open · $"));
            }
            if (crewRevivedFrame != Time.frameCount && Pressed(KeyCode.E) && InWorkshopRange) OpenField(FieldPanel.Workshop);
        }
    }
}
