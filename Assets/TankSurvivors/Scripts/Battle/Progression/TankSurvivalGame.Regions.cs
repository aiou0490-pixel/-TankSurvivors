using UnityEngine;
using System.Collections.Generic;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        [SerializeField] private GameObject roadsideShelterPrefab;
        [SerializeField] private GameObject roadsideRubblePrefab;
        [SerializeField] private Material icePatchMaterial;
        [SerializeField] private GameObject roadsideTreePrefab;
        [SerializeField] private GameObject roadsideSplintersPrefab;
        [SerializeField] private GameObject roadsideVehicleWreckPrefab;
        [SerializeField] private GameObject cargoPlaneVisualPrefab;
        [SerializeField] private GameObject harborPortalVisual, freightLoadVisual, refineryFireVisual;
        private bool landscapeSkyFollowsWeather;
        private Color clearWeatherBackground;
        private CameraClearFlags clearWeatherFlags;
        private string region;
        private ParticleSystem stormEmitter, frontEmitter;
        private bool startFog, frontActive, trainWasPassing, landed;
        private Color startFogColor;
        private FogMode startFogMode;
        private float startFogNear,startFogFar,regionAt,regionHitAt,frontAt,frontEnd;
        private Vector3 site;
        private Transform regionModel, cargo, collapse;
        private TankNeutralVehicle weakStructure;
        private readonly List<Transform> flames = new();
        private readonly List<Transform> ice = new();
        private readonly Transform[] warnings = new Transform[3];
        private int waveCount;
        private float zoneTime,zoneWait;
        private int previousBand;
        private string frontLabel;
        private string regionHint;
        private Vector3 RegionSpot(float min,float max)
        {
            var p=FieldSpot(Vector3.zero,min,max);
            reserved.Add(p);
            return p;
        }

        private static Transform Surface(Transform root,Vector3 p,float radius,Color color)
        {
            var disc=Block(root,"Ground",PrimitiveType.Cylinder,Vector3.zero,new(radius*2,.04f,radius*2),color);
            disc.position=OnFloor(p)+Vector3.up*.05f;
            return disc;
        }
        private void BuildRoadside(Vector3 p,int variant)
        {
            if (GroundDistance(p,Vector3.zero)<6) return;
            var root=FieldNode("Breakable cover",p);
            root.gameObject.SetActive(false);
            root.gameObject.layer=TankBattlefield.CoverLayer;
            var collider=root.gameObject.AddComponent<BoxCollider>();
            var intact=new GameObject("Intact").transform;
            intact.SetParent(root,false);
            var wreck=new GameObject("Debris").transform;
            wreck.SetParent(root,false);
            Color wood=new(.52f,.31f,.14f), stone=new(.48f,.5f,.51f);
            Vector3 size;
            switch (variant)
            {
                case 0:
                    size=new(3.4f,1.22f,.32f);
                    for(int i=-1;i<=1;i++) Tile(intact,new(i*1.45f,.65f,0),new(.19f,1.3f,.24f),wood);
                    for(int i=0;i<2;i++) Tile(intact,new(0,.45f+i*.58f,0),new(3.4f,.24f,.17f),wood*1.28f);
                    break;
                case 1:
                    size=new(.78f,3,.78f);
                    if (roadsideTreePrefab)
                    {
                        Instantiate(roadsideTreePrefab, intact, false);
                        break;
                    }
                    Tile(intact,new(0,1.45f,0),new(.55f,2.9f,.55f),wood);
                    for(int i=0;i<3;i++) Block(intact,"Leaves",PrimitiveType.Sphere,new((i-1)*.75f,3.2f+(i%2)*.85f,0),new(2,2.4f,2),new Color(.18f,.46f,.23f));
                    break;
                case 2:
                    size=new(2,1.6f,3.6f);
                    var car=FieldTruck(p,new(.66f,.26f,.15f),"Abandoned vehicle");
                    car.SetParent(intact,false);
                    car.localPosition=Vector3.zero;
                    break;
                default:
                    size=new(3.6f,3,3);
                    if (roadsideShelterPrefab)
                    {
                        Instantiate(roadsideShelterPrefab, intact, false);
                        break;
                    }
                    Tile(intact,new(0,1.45f,0),size,stone);
                    Tile(intact,new(0,3.02f,0),new(3.9f,.25f,3.3f),DarkField);
                    Tile(intact,new(-.8f,1,-1.55f),new(.9f,2,.13f),wood);
                    Tile(intact,new(.7f,1.6f,-1.55f),new(1,.68f,.1f),DarkField);
                    break;
            }
            var debrisPrefab = variant == 3 ? roadsideRubblePrefab : variant == 2 ? roadsideVehicleWreckPrefab : roadsideSplintersPrefab;
            if (debrisPrefab)
            {
                Instantiate(debrisPrefab, wreck, false);
            }
            else
            {
                for(int i=0;i<5;i++)
                    Tile(wreck,new((i-2)*.5f,.15f,Mathf.Sin(i)*.56f),new(.57f,.23f,.44f),variant<2 ? wood : stone).localRotation=Quaternion.Euler(0,32*i,12*i);
            }
            collider.size=size;
            collider.center=Vector3.up*size.y*.5f;
            var obstacle=root.gameObject.AddComponent<TankNeutralVehicle>();
            obstacle.Configure(intact.gameObject,wreck.gameObject,variant+1);
            root.gameObject.SetActive(true);
            if (variant==3 && !weakStructure) weakStructure=obstacle;
            Physics.SyncTransforms();
            streetNavigation?.RefreshCover(collider.bounds);
            streetNavigation?.UpdateTarget(Vector3.zero);
        }
        private void BuildRegion()
        {
            region=gameObject.scene.name;
            startFog=RenderSettings.fog;
            startFogMode=RenderSettings.fogMode;
            startFogColor=RenderSettings.fogColor;
            startFogNear=RenderSettings.fogStartDistance;
            startFogFar=RenderSettings.fogEndDistance;
            bool winter=region==TankCampaign.WinterScene, desert=region=="DesertOutpost";
            bool cityOrAirfield = region is "UrbanCrossroads" or TankCampaign.RailScene or TankCampaign.AirbaseScene or "FreightTerminal" or TankCampaign.DowntownScene or TankCampaign.RefineryScene;
            landscapeSkyFollowsWeather = arenaCamera && (cityOrAirfield ||
                ((winter || region == TankCampaign.PlainsScene) && arenaCamera.clearFlags == CameraClearFlags.Skybox));
            if (landscapeSkyFollowsWeather)
            {
                clearWeatherFlags = arenaCamera.clearFlags;
                clearWeatherBackground = arenaCamera.backgroundColor;
            }
            frontLabel=winter ? L("눈보라","Snow") : desert ? L("모래폭풍","Sandstorm") : region==TankCampaign.PlainsScene ? L("안개","Fog") : L("폭우","Rain");
            if (arenaCamera && region!=TankCampaign.PlainsScene)
            {
                frontEmitter=battleEffects.StartWeather(arenaCamera.transform,
                    winter ? new Color(.97f,.99f,1,.87f) : desert ? new Color(.88f,.65f,.31f,.54f) : new Color(.68f,.83f,.98f,.58f),winter);
                if (!winter && !desert)
                {
                    frontEmitter.transform.localRotation=Quaternion.Euler(80,0,0);
                    var main=frontEmitter.main;
                    main.startSpeed=22;
                    main.startSize=.09f;
                    var renderer=frontEmitter.GetComponent<ParticleSystemRenderer>();
                    renderer.renderMode=ParticleSystemRenderMode.Stretch;
                    renderer.velocityScale=.035f;
                    renderer.lengthScale=2.5f;
                }
                frontEmitter.gameObject.SetActive(false);
            }
            for(int i=0;i<8;i++) BuildRoadside(RegionSpot(14,65),i%4);
            neutralVehicles=FindObjectsByType<TankNeutralVehicle>(FindObjectsSortMode.None);
            site=RegionSpot(17,37);
            switch (region)
            {
                case TankCampaign.WinterScene:
                    regionHint=L("빙판 · 제동과 선회 감소","Ice · reduced grip");
                    for (int i = 0; i < 5; i++)
                    {
                        var patch = Surface(fieldRoot, i == 0 ? site : RegionSpot(12,60), 6, new(.55f,.81f,.93f));
                        if (icePatchMaterial)
                        {
                            var surface = patch.GetComponent<Renderer>();
                            surface.sharedMaterial = icePatchMaterial;
                            surface.SetPropertyBlock(null);
                        }
                        ice.Add(patch);
                    }
                    break;
                case "DesertOutpost":
                    regionHint=L("이동하는 모래폭풍","Moving sand front");
                    regionModel=FieldNode("Dust front",site);
                    for(int i=-3;i<=3;i++)
                        battleEffects.StartAmbientSmoke(Tile(regionModel,new(0,0,i*6),Vector3.one*.04f,AmberField));
                    break;
                case TankCampaign.PlainsScene:
                    regionHint=L("중계소 확보 시 주기적 광역 탐지","Secure relay for scan pulses");
                    break;
                case "UrbanCrossroads":
                    regionHint=L("교통사고 · 차량을 파괴해 우회로 확보","Wrecks · clear a route");
                    for(int i=0;i<4;i++) BuildRoadside(RegionSpot(10,42),2);
                    neutralVehicles=FindObjectsByType<TankNeutralVehicle>(FindObjectsSortMode.None);
                    break;
                case TankCampaign.RailScene:
                    regionHint=L("열차 통과 후 보급품 하차","Supply after train passage");
                    break;
                case TankCampaign.AirbaseScene:
                    regionHint=L("수송기 착륙 · 보급 하역","Cargo plane delivery");
                    regionModel=FieldNode("Cargo plane",site);
                    if (cargoPlaneVisualPrefab)
                    {
                        Instantiate(cargoPlaneVisualPrefab, regionModel, false);
                        break;
                    }
                    Block(regionModel,"Hull",PrimitiveType.Capsule,new(0,1.4f,0),new(2.4f,5,2.4f),Color.gray).localRotation=Quaternion.Euler(90,0,0);
                    Tile(regionModel,new(0,1.8f,0),new(15,.38f,2.4f),Color.gray);
                    Tile(regionModel,new(0,2.6f,-4),new(.4f,3.2f,1.7f),Teal);
                    Tile(regionModel,new(0,2.9f,-4),new(6,.25f,1.3f),Color.gray);
                    for(int i=-1;i<=1;i+=2) Tile(regionModel,new(3.8f*i,1.1f,0),new(1.1f,1.1f,3.1f),DarkField);
                    break;
                case "FreightTerminal":
                    regionHint=L("크레인 · 매달린 화물 주의","Crane · avoid cargo");
                    regionModel=FieldNode("Gantry",site);
                    if (harborPortalVisual)
                        Instantiate(harborPortalVisual, regionModel, false).transform.localScale = new Vector3(.95f, 1.06f, .85f);
                    else
                    {
                        for (int i=-1;i<=1;i+=2) Tile(regionModel,new(i*8,5,0),new(.7f,10,.7f),AmberField);
                        Tile(regionModel,new(0,10,0),new(17,.72f,1.1f),AmberField);
                    }
                    cargo=FieldNode("Moving freight",site);
                    if (freightLoadVisual)
                    {
                        Transform load = Instantiate(freightLoadVisual, cargo, false).transform;
                        load.localScale = new Vector3(.56f, .8f, .82f);
                        load.localPosition = Vector3.up * .2f;
                    }
                    else Tile(cargo,new(0,1.4f,0),new(4.6f,2.4f,2.5f),new Color(.71f,.26f,.13f));
                    for(int i=-1;i<=1;i+=2) Tile(cargo,new(i*1.8f,6,0),new(.08f,7,.08f),DarkField);
                    break;
                case TankCampaign.DowntownScene:
                    regionHint=L("건물 붕괴 · 주황 지역 이탈","Collapse · avoid orange area");
                    break;
                case TankCampaign.RefineryScene:
                    regionHint=L("화재 확산 · 발화 지점 주의","Spreading fire");
                    for(int i=0;i<6;i++)
                    {
                        var fire=FieldNode("Fire",OnFloor(site+new Vector3(i*3,0,Mathf.Sin(i)*2)));
                        Surface(fire,fire.position,3.3f,new(.9f,.24f,.04f));
                        if (refineryFireVisual) Instantiate(refineryFireVisual, fire, false);
                        else for(int j=-1;j<=1;j++) Block(fire,"Flame",PrimitiveType.Sphere,new(j,.55f,0),new(1.1f,1.9f,.86f),j==0 ? Color.yellow : AmberField);
                        battleEffects.StartAmbientSmoke(fire);
                        flames.Add(fire);
                    }
                    break;
            }
        }
        private bool IceAt(Vector3 p)
        {
            foreach (var patch in ice) if (GroundDistance(patch.position,p)<6) return true;
            return false;
        }
        private void ResetRegion()
        {
            ClearZones();
            RemoveField(ref collapse);
            zoneWait=5;
            previousBand=0;
            frontAt=32;
            frontEnd=0;
            regionHitAt=0;
            regionAt=30;
            trainWasPassing=landed=false;
            if (regionModel && region!= "FreightTerminal") regionModel.gameObject.SetActive(false);
            if (cargo) cargo.position=site;
            foreach(var f in flames) f.gameObject.SetActive(false);
            Weather(false);
            foreach(var v in neutralVehicles) streetNavigation?.RefreshCover(v.CoverBounds);
        }
        private void Weather(bool active)
        {
            frontActive=active;
            if (frontEmitter)
            {
                frontEmitter.gameObject.SetActive(active);
                if (active) frontEmitter.Play();
            }
            if (stormEmitter)
            {
                stormEmitter.gameObject.SetActive(!active);
                if (!active && !stormEmitter.isPlaying) stormEmitter.Play();
            }
            RenderSettings.fog=active || startFog;
            RenderSettings.fogMode=active ? FogMode.Linear : startFogMode;
            RenderSettings.fogStartDistance=active ? 5 : startFogNear;
            RenderSettings.fogEndDistance=active ? 51 : startFogFar;
            RenderSettings.fogColor=!active ? startFogColor :
                region=="DesertOutpost" ? new(.74f,.54f,.33f) :
                region==TankCampaign.WinterScene ? new(.77f,.85f,.93f) : operation==Operation.Night ? new(.09f,.12f,.17f) : new(.36f,.46f,.53f);
            if (landscapeSkyFollowsWeather)
            {
                arenaCamera.clearFlags = active ? CameraClearFlags.SolidColor : clearWeatherFlags;
                arenaCamera.backgroundColor = active ? RenderSettings.fogColor : clearWeatherBackground;
            }
        }
        private void GroundSupply(Vector3 position)
        {
            if (!supplyCratePrefab || supplyDrops.Count>=4) return;
            var p=OnFloor(position);
            var box=Instantiate(supplyCratePrefab,p+Vector3.up*CrateHeight,Quaternion.identity,transform).transform;
            var chute=box.Find("Parachute");
            if (chute) chute.gameObject.SetActive(false);
            supplyDrops.Add(new SupplyDrop{ Root=box, Landing=p, Height=CrateHeight, Landed=true, Canopy=chute });
            PushEvent(L("지도 보급품 도착 · S","Local supply · S"));
        }

        private void Danger(Vector3 p, float radius, int loss, DamageSource source)
        {
            if (elapsed < regionHitAt || GroundDistance(p,tank.position)>radius) return;
            regionHitAt=elapsed+1.5f;
            HurtPlayer(loss, source);
        }
        private void TickRegion(float dt)
        {
            if (!frontActive && elapsed >= frontAt)
            {
                Weather(true);
                frontEnd=elapsed+19;
                PushEvent(frontLabel);
            }
            if (frontActive && elapsed>=frontEnd) { Weather(false); frontAt=elapsed+fieldRandom.Next(28,46); }
            switch (region)
            {
                case "DesertOutpost":
                    regionModel.gameObject.SetActive(frontActive);
                    if (frontActive)
                    {
                        regionModel.position=OnFloor(new Vector3(Mathf.Lerp(-arenaLimit,arenaLimit,1-(frontEnd-elapsed)/19),0,tank.position.z));
                        RenderSettings.fogEndDistance=Mathf.Lerp(29,72,Mathf.Clamp01(Mathf.Abs(tank.position.x-regionModel.position.x)/24));
                    }
                    break;
                case TankCampaign.PlainsScene:
                    if (relayObjective && relayObjective.Secured && elapsed>=regionAt)
                    {
                        scanUntil=elapsed+10; regionAt=elapsed+28;
                        PushEvent(L("중계소 정찰 · 10초","Relay scan · 10s"));
                    }
                    break;
                case TankCampaign.RailScene:
                    if (railCrossing)
                    {
                        if (trainWasPassing && !railCrossing.Passing)
                            GroundSupply(FieldSpot(new Vector3(tank.position.x,0,railCrossing.TrackZ),6,15));
                        trainWasPassing=railCrossing.Passing;
                    }
                    break;
                case TankCampaign.AirbaseScene:
                    if (elapsed<35 || elapsed>54) { regionModel.gameObject.SetActive(false); break; }
                    regionModel.gameObject.SetActive(true);
                    float approach=Mathf.Clamp01((elapsed-35)/10);
                    float takeoff=Mathf.Clamp01((elapsed-47)/7);
                    regionModel.position=site+Vector3.forward*((approach-1)*85+takeoff*85)+Vector3.up*((1-approach)*(1-approach)*23+takeoff*23);
                    if (!landed && elapsed>=45) { landed=true; GroundSupply(site); }
                    break;
                case "FreightTerminal":
                    cargo.position=OnFloor(site+Vector3.right*(Mathf.Sin(elapsed*.55f)*5.5f));
                    Danger(cargo.position, 2.5f, 6, DamageSource.Freight);
                    break;
                case TankCampaign.DowntownScene:
                    if (weakStructure && !weakStructure.IsDestroyed && elapsed>=regionAt-5 && !collapse)
                    {
                        collapse=Surface(fieldRoot,weakStructure.transform.position,6,AmberField);
                        PushEvent(L("건물 붕괴 5초 전","Collapse in 5s"));
                    }
                    if (collapse && (weakStructure.IsDestroyed || elapsed>=regionAt))
                    {
                        if (!weakStructure.IsDestroyed)
                        {
                            Danger(collapse.position, 6, 12, DamageSource.Collapse);
                            DamageNeutralVehicle(weakStructure.GetComponent<Collider>(),99);
                        }
                        RemoveField(ref collapse);
                    }
                    break;
                case TankCampaign.RefineryScene:
                    for (int i=0;i<flames.Count;i++)
                    {
                        var f=flames[i];
                        bool burning=elapsed>15+i*9;
                        if (f.gameObject.activeSelf!=burning) f.gameObject.SetActive(burning);
                        if (!burning) continue;
                        f.localScale=new Vector3(1,1+.27f*Mathf.Sin(elapsed*6+i),1);
                        Danger(f.position, 3.3f, 5, DamageSource.Fire);
                    }
                    break;
            }
        }

        private void ClearZones()
        {
            CancelBossZoneWave();
            previousBand=0;
            zoneWait=5;
        }

        private void CancelBossZoneWave()
        {
            for(int i=0;i<warnings.Length;i++) RemoveField(ref warnings[i]);
            waveCount=0;
            zoneTime=0;
        }
        private void TickBossZones(Unit boss,float dt)
        {
            if (!fieldRoot || (boss.Boss==BossKind.Battleship && navalPhase==NavalPhase.Inbound)) return;
            int band=boss.Health<=boss.MaxHealth*.25f ? 2 : boss.Health<=boss.MaxHealth*.70f ? 1 : 0;
            if (band==0) return;
            if (band>previousBand)
            {
                previousBand=band;
                zoneWait=1;
                PushEvent(band==2 ? L("보스 최종 단계","Boss · final phase") : L("보스 위험 구역 활성화","Boss · danger zones"));
            }
            if (waveCount==0)
            {
                zoneWait-=dt;
                if (zoneWait>0) return;
                zoneTime=band==1 ? 3f : 2.3f;
                waveCount=band+1;
                var axis=boss.Airborne ? tank.forward : boss.Boss==BossKind.Pmc ? tank.right : Vector3.right;
                for(int i=0;i<waveCount;i++)
                {
                    float offset=i==0 ? 0 : i==1 ? 6 : -6;
                    var p=tank.position+Flat(axis).normalized*offset;
                    if (boss.Boss==BossKind.Battleship && i!=0) p+=Vector3.forward*4;
                    warnings[i]=Surface(fieldRoot,p,2.8f,new(.94f,.22f,.12f));
                }
                sound?.Play(TankAudio.Sound.Warning,.52f);
                return;
            }
            zoneTime-=dt;
            if (zoneTime>0) return;
            bool inside=false;
            for(int i=0;i<waveCount;i++)
            {
                Vector3 p=warnings[i].position;
                inside |= GroundDistance(p,tank.position)<2.8f;
                battleEffects.TankExplosion(p);
                RemoveField(ref warnings[i]);
            }
            if (inside) HurtPlayer(9, boss.Boss switch
            {
                BossKind.Helicopter => DamageSource.HeliZone,
                BossKind.Pmc => DamageSource.PmcZone,
                _ => DamageSource.NavalZone
            });
            waveCount=0;
            zoneWait=band==1 ? 12 : 8;
        }
    }
}
