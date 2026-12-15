using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        private int workshopDeal;
        private void OpenField(FieldPanel panel)
        {
            if (FieldOpen || health<=0 || stageCleared) return;
            fieldPanel=panel;
            SetPointerCapture(false);
            sound?.Play(TankAudio.Sound.Click);
        }
        private int FieldPrice(int i)
        {
            if (fieldPanel==FieldPanel.Supply) return 0;
            int price=i==0 ? 4 : i==1 ? 9 : 7;
            return Mathf.CeilToInt(price * ShopDiscount * (i==workshopDeal ? .6f : 1f));
        }
        private bool CanPickField(int i) => i>=0 && i<3 && gold>=FieldPrice(i) && (i!=0 || health<MaxHealth);
        private void PickField(int index)
        {
            if (!FieldOpen || health<=0 || paused) return;
            bool shop=fieldPanel==FieldPanel.Workshop;
            if (index==3 && shop)
            {
                nextWorkshop=elapsed+14;
            }
            else
            {
                if (!CanPickField(index)) return;
                gold-=FieldPrice(index);
                if (index==0) Heal(shop ? 35 : Mathf.CeilToInt(MaxHealth*.45f));
                else if (index==1) upgrades++;
                else if (shop) { maxHealthBonus+=12; Heal(12); }
                else AwardGold(12);
                if (shop) nextWorkshop=-1;
                sound?.Play(TankAudio.Sound.Purchase,.7f);
            }
            if (shop)
            {
                shopOpen=false;
                if (workshop) workshop.gameObject.SetActive(false);
            }
            fieldPanel=FieldPanel.Closed;
            SetPointerCapture(upgrades==0 && !stageCleared);
        }

        private void DrawFieldPanel(float width,float height)
        {
            bool shop=fieldPanel==FieldPanel.Workshop;
            float x=width*.5f-315,y=height*.5f-155;
            var accent=shop ? WtGreen : WtCyan;
            TankGui.Fill(new Rect(0,0,width,height),new Color(.02f,.04f,.05f,.64f));
            TankGui.Fill(new Rect(x,y,630,310),OverlayPanel);
            TankGui.Fill(new Rect(x,y,630,4),accent);
            GUI.Label(new Rect(x,y+19,630,32),shop ? L("이동 상점","FIELD WORKSHOP") : L("보급품 도착","SUPPLY DROP"),panelTitle);
            GUI.Label(new Rect(x,y+58,630,25),$"HP  {health}/{MaxHealth}      ·      {gold} G      /      "+(shop ? L("한 번만 구매 가능","One purchase") : L("보상 하나 선택","Choose one reward")),panelText);
            for(int i=0;i<3;i++)
            {
                float left=x+21+i*198;
                TankGui.Fill(new Rect(left,y+105,190,118),new Color(.11f,.16f,.18f));
                bool deal=shop && i==workshopDeal;
                TankGui.Fill(new Rect(left,y+105,190,3),deal ? Accent : accent);
                string title=i==0 ? L("현장 수리","Repair") : i==1 ? L("강화 선택권","Upgrade") : shop ? L("장갑 보강","Armor") : L("골드","Gold");
                string value=i==0 ? (shop ? "+35 HP" : "+45% HP") : i==1 ? L("카드 +1","+1 card") : shop ? L("최대 체력 +12","+12 max HP") : "+12 G";
                GUI.Label(new Rect(left,y+114,190,24),title,panelText);
                GUI.Label(new Rect(left,y+139,190,22),value,deal ? goldText : smallText);
                GUI.enabled=CanPickField(i);
                string action=shop ? (deal ? L("특가 ","Deal ") : "")+FieldPrice(i)+" G" : L("수령","Claim");
                if (i==0 && health>=MaxHealth) action=L("체력 최대","Full HP");
                if (GUI.Button(new Rect(left+8,y+173,174,39),$"[{i+1}]  {action}",overlayButton))
                {
                    GUI.enabled=true;
                    PickField(i);
                    return;
                }
                GUI.enabled=true;
            }
            if (shop)
            {
                if (GUI.Button(new Rect(x+190,y+247,250,38),L("[4] 나중에 방문","[4] Come back later"),overlayButton)) PickField(3);
            }
            else GUI.Label(new Rect(x,y+250,630,26),L("숫자키 1~3 또는 클릭으로 선택","Use 1–3 or click to choose"),smallText);
        }

        private static readonly Color ArchiveBlue = new(.12f, .56f, 1f);
        private Color MissionColor => operation == Operation.Collect ? ArchiveBlue : WtCyan;

        // Use the camera's horizontal bearing even when the next crate is behind the player.
        private Vector2 ArchiveDirection()
        {
            var delta = Flat(missionPoint - tank.position);
            if (delta.sqrMagnitude < .001f) return Vector2.zero;
            float bearing = Yaw(delta) - arenaCamera.transform.eulerAngles.y;
            return Rotate(Vector2.down, bearing);
        }

        private void DrawArchiveArrow(float height)
        {
            if (operation != Operation.Collect || !MissionMarked || missionObject == null) return;
            Vector2 forward = ArchiveDirection();
            if (forward == Vector2.zero) return;
            Vector2 side = new(-forward.y, forward.x);
            Vector2 origin = new Vector2(hudWidth, height) * .5f;
            Vector2 tip = origin + forward * 148f;
            Vector2 basePoint = tip - forward * 19f;
            Vector2 wing = side * 17f;
            Vector2 tail = tip - forward * 35f;
            // Dark outline preserves the blue silhouette on both snow and bright skies.
            void Arrow(float width, Color color)
            {
                Line(tail, tip, width, color);
                Line(basePoint - wing, tip, width, color);
                Line(basePoint + wing, tip, width, color);
            }
            Arrow(13f, new Color(.02f, .09f, .2f, .92f));
            Arrow(8f, ArchiveBlue);
            Vector2 tag = origin + forward * 86f;
            Box(tag.x - 29f, tag.y - 12f, 58f, 24f, new Color(.015f, .065f, .14f, .91f));
            Text(tag.x - 29f, tag.y - 12f, 58f, 24f,
                TankHudText.Meters(Mathf.RoundToInt(GroundDistance(missionPoint, tank.position))),
                15, new Color(.66f, .88f, 1f), TextAnchor.MiddleCenter, true);
        }

        private void FieldMarkers()
        {
            if (MissionMarked) WorldMarker(missionPoint+Vector3.up*3.8f,"M",MissionColor,true,Mathf.RoundToInt(GroundDistance(tank.position,missionPoint)));
            if (shopOpen) WorldMarker(shopPoint+Vector3.up*3,"$",WtGreen,true);
            if (eventObject) WorldMarker(eventObject.position+Vector3.up*3,"E",WtOrange,true);
            if (ally) WorldMarker(ally.position+Vector3.up*3,L("지원차","Support"),WtGreen,false);
            if (escortTruck && escortTruck.gameObject.activeSelf) WorldMarker(escortTruck.position+Vector3.up*3,L("호위","Convoy"),WtCyan,false);
            for (int i=0;i<waveCount;i++) WorldMarker(warnings[i].position+Vector3.up*1.2f,"!",WtRed,false);
        }
        private void FieldMap(float x,float y,float size)
        {
            void Mark(Vector3 p,Color c,string label) => Diamond(MapPoint(p,x,y,size,out _),8,c,label);
            if (InboundCargo) Mark(site,WtCyan,"S");
            if (MissionMarked) Mark(missionPoint,MissionColor,"M");
            if (eventObject) Mark(eventObject.position,WtOrange,"E");
            if (shopOpen) Mark(shopPoint,WtGreen,"$");
            if (ally) Mark(ally.position,WtGreen,"+");
            if (escortTruck) Mark(escortTruck.position,WtCyan,"T");
            for(int i=0;i<waveCount;i++) Mark(warnings[i].position,WtRed,"!");
            if (collapse) Mark(collapse.position,WtOrange,"!");
            if (cargo) Mark(cargo.position,WtOrange,"!");
            foreach (var f in flames) if (f.gameObject.activeSelf) Mark(f.position,WtRed,"!");
        }
        private float fieldStatusAt;
        private string sideLine, shopLine;
        private readonly HudLabel allyTimeLabel = new(), zoneTimeLabel = new();
        private void DrawFieldStatus()
        {
            if (!fieldRoot) return;
            if (elapsed >= fieldStatusAt)
            {
                fieldStatusAt=elapsed+.2f;
                if (eventObject)
                {
                    string status=encounter==Encounter.Courier ? $"  HP {courierHealth:0}" : eventHeld>0 ? $"  {eventHeld:0.0}/3" : "";
                    if (encounter == Encounter.Rescue) status += RescueHoldLabel(eventRescueInRange, eventHeld, eventRescueGraceLeft);
                    sideLine="E   "+EventTitle()+status+"   ·   "+Mathf.CeilToInt(eventEnd-elapsed)+"s";
                }
                if (shopOpen)
                {
                    string place = quay ? L("B01 정비소", "B01 workshop") : L("이동 상점", "Workshop");
                    // A full-health tank cannot buy repairs.
                    int lowest = Mathf.Min(FieldPrice(1), FieldPrice(2));
                    if (health < MaxHealth) lowest = Mathf.Min(lowest, FieldPrice(0));
                    shopLine = InWorkshopRange
                        ? (TankGui.Ko ? $"[E] {place} · 보유 {gold}G · 최저 {lowest}G" : $"[E] {place} · {gold}G · from {lowest}G")
                        : $"{place}  ·  {TankHudText.Meters(Mathf.RoundToInt(GroundDistance(tank.position,shopPoint)))}";
                }
                if (ally)
                {
                    int seconds = Mathf.CeilToInt(allyEnd - elapsed);
                    if (allyTimeLabel.Changed(seconds))
                        allyTimeLabel.Text = L("정비 지원  ", "Support  ") + TankHudText.Num(seconds) + "s";
                }
            }
            float x=hudWidth-452,y=108;
            void Row(string title,Color color)
            {
                Box(x,y,412,30,new Color(.025f,.05f,.07f,.8f));
                Box(x,y,4,30,color);
                Text(x+14,y,388,29,title,16,color,TextAnchor.MiddleLeft,true);
                y+=32;
            }
            if (waveCount > 0)
            {
                if (zoneTimeLabel.Changed(Mathf.RoundToInt(zoneTime * 10f)))
                    zoneTimeLabel.Text = L("위험 지역 이탈  ", "Leave danger zone  ") + zoneTime.ToString("0.0") + "s";
                Row(zoneTimeLabel.Text, WtRed);
            }
            if (eventObject && sideLine!=null) Row(sideLine,WtOrange);
            if (shopOpen && shopLine!=null) Row(shopLine,WtGreen);
            if (InboundCargo) Row(L("수송기 접근 · S 하역 예정","Cargo inbound · S drop zone"),WtCyan);
            if (ally && allyTimeLabel.Text.Length > 0) Row(allyTimeLabel.Text, WtGreen);
            if (frontActive) Row(frontLabel,WtGrey);
            if (elapsed<12 && !string.IsNullOrEmpty(regionHint)) Row(regionHint,WtCyan);
            if (IceAt(tank.position)) Row(L("빙판 주행 중","Low grip"),WtOrange);
            if (elapsed<scanUntil) Row(L("광역 탐지 활성화","Relay scan active"),WtCyan);
        }
    }
}
