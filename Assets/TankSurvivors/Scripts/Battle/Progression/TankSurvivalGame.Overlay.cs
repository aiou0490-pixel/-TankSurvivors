using UnityEngine;

namespace TankSurvivors
{
    /// <summary>Full-screen overlays: upgrade cards, the stage-clear shop and route choice, and the quit toast.</summary>
    public sealed partial class TankSurvivalGame
    {
        // ================================================================ overlay UI
        private static GUIStyle cardTitle, cardText, cardKey, panelTitle, panelText, goldText, smallText, overlayButton;
        private static readonly Color Accent = new(1f, .74f, .28f);
        private static readonly Color OverlayPanel = new(.04f, .05f, .05f, .9f);

        private void DrawRunOverlay()
        {
            if (cardTitle == null)
            {
                cardTitle = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont,  fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter, normal = { textColor = Accent } };
                cardText = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont,  fontSize = 13, alignment = TextAnchor.UpperCenter, wordWrap = true, normal = { textColor = new Color(.88f, .94f, .96f) } };
                cardKey = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont,  fontSize = 12, alignment = TextAnchor.LowerCenter, normal = { textColor = new Color(.6f, .7f, .74f) } };
                panelTitle = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont,  fontSize = 23, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(.95f, .96f, .95f) } };
                panelText = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont,  fontSize = 15, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(.88f, .94f, .96f) } };
                goldText = new GUIStyle(panelText) { fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, .8f, .35f) } };
                smallText = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont,  fontSize = 13, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(.88f, .94f, .96f) } };
                overlayButton = TankGui.FlatButton(14);
            }
            var previous = GUI.matrix;
            float scale = Mathf.Min(Screen.width / 960f, Screen.height / 540f);
            float width = Screen.width / scale, height = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            if (health > 0)
            {
                if (FieldOpen) DrawFieldPanel(width,height);
                else if (upgrades > 0) DrawUpgradeCards(width, height);
                else if (stageCleared) DrawShop(width, height);
            }
            if (Time.unscaledTime < menuConfirmUntil && health > 0)
            {
                var toast = new Rect(width / 2f - 150f, height * .33f, 300f, 28f);
                TankGui.Fill(toast, OverlayPanel);
                GUI.Label(toast, L("M을 다시 누르면 메인 메뉴로 돌아갑니다", "Press M again to quit to the main menu"), smallText);
            }
            GUI.matrix = previous;
        }

        private void DrawUpgradeCards(float width, float height)
        {
            if (!offerRolled) RollUpgrades();
            TankGui.Fill(new Rect(0, 0, width, height), new Color(.02f, .04f, .05f, .6f));
            GUI.Label(new Rect(0,height/2-212,width,38), (prizePending ? L("선봉대장 보상","VANGUARD REWARD") : L("강화 선택","CHOOSE AN UPGRADE")) + "  ·  " + upgrades, panelTitle);
            GUI.Label(new Rect(0,height/2-174,width,25),PassiveLabel() + "     /     " + SkillName + " Lv." + SkillRank + "     /     " + L("제외 가능 ","Exclusions ") + (3-bans),smallText);
            float cardW = offeredCount == 4 ? 221f : 278f;
            const float cardH = 217f, gap = 12f;
            float left = (width - (cardW * offeredCount + gap * (offeredCount - 1))) / 2f;
            float top = height / 2f - 130f;
            for (int i = 0; i < offeredCount; i++)
            {
                var card = new Rect(left + i * (cardW + gap), top, cardW, cardH);
                float entry=reducedMotion?1:Mathf.Clamp01((Time.unscaledTime-cardAt-i*.045f)*5);
                card.y+=26*(1-entry)*(1-entry);
                bool hover = card.Contains(Event.current.mousePosition);
                var id = offered[i];
                int grade = Grade(id);
                Color tint = Color.Lerp(gradeColors[grade],Color.white,IsEvolution(id)&&!reducedMotion?.22f+.19f*Mathf.Sin(Time.unscaledTime*4):0f);
                TankGui.Fill(card, OverlayPanel);
                TankGui.Fill(new Rect(card.x,card.y,cardW,4),tint);
                TankGui.Fill(new Rect(card.x,card.y+4,cardW,31),new Color(tint.r,tint.g,tint.b,hover ? .31f : .14f));
                var original = goldText.normal.textColor;
                goldText.normal.textColor = tint;
                GUI.Label(new Rect(card.x,card.y+6,cardW,25),GradeName(grade),goldText);
                goldText.normal.textColor = original;
                GUI.Label(new Rect(card.x+4,card.y+45,cardW-8,25),offeredTitle[i],cardTitle);
                GUI.Label(new Rect(card.x+10,card.y+76,cardW-20,46),offeredDetail[i],cardText);
                TankGui.Fill(new Rect(card.x+16,card.y+121,cardW-32,1),new Color(1,1,1,.2f));
                smallText.wordWrap = true;
                smallText.fontSize = offeredCount == 4 ? 12 : 13;
                GUI.Label(new Rect(card.x+4,card.y+124,cardW-8,62),hints[i],smallText);
                smallText.fontSize = 13;
                GUI.Label(new Rect(card.x,card.y,cardW,cardH-9),CardKeys[i],cardKey);
                if (GUI.Button(card,GUIContent.none,GUIStyle.none)) { ChooseUpgrade(i+1); return; }
                GUI.enabled = CanExclude(id);
                if (GUI.Button(new Rect(card.x,card.yMax+6,cardW,27),GUI.enabled ? L("이번 캠페인에서 제외","Exclude from run") : L("제외 불가","Locked"),overlayButton))
                {
                    GUI.enabled = true;
                    ExcludeCard(i);
                    return;
                }
                GUI.enabled = true;
            }
            if (readyEvolutions.Count > evolutionSlots &&
                GUI.Button(new Rect(width / 2f - 165f, top + cardH + 97f, 330f, 32f),
                    L("[5] 다른 진화 보기", "[5] Browse evolutions"), overlayButton)) CycleEvolutions();
            bool change = CanChange();
            GUI.enabled = change && gold >= RollCost;
            string price = RollCost == 0 ? (TankGui.Ko ? $"무료 {2-rerolls}/2" : $"Free {2-rerolls}/2") : $"{RollCost} G";
            string action = change ? L("다시 뽑기", "Reroll") : L("남은 카드 없음", "No alternatives");
            if (GUI.Button(new Rect(width / 2f - 165f, top + cardH + 51f, 330f, 38f),
                $"[R]  {action}   ·   {price}      |      {gold} G", overlayButton)) Reroll();
            GUI.enabled = true;
        }

        private static readonly string[] CardKeys = { "[1]", "[2]", "[3]", "[4]" };
        private static readonly string[] KoreanShop = { "체력 40 회복", "최대 체력 +15", "강화 카드" };
        private static readonly string[] ShopNames = { "Repair +40 HP", "Armor: Max HP +15", "Upgrade card" };

        private void DrawShop(float width, float height)
        {
            TankGui.Fill(new Rect(0, 0, width, height), new Color(.02f, .04f, .05f, .6f));
            bool campaignResult = FinalStage && !TankEndgame.Special;
            float w = campaignResult ? 700f : 530f, h = campaignResult ? 400f : FinalStage ? 330f : 460f;
            float left = (width - w) / 2f, top = (height - h) / 2f;
            TankGui.Fill(new Rect(left, top, w, h), OverlayPanel);
            TankGui.Fill(new Rect(left, top, w, 3f), Accent);
            if (FinalStage)
            {
                GUI.Label(new Rect(left, top + 30f, w, 34f), (TankEndgame.Special?SpecialStatus():L("캠페인 완료", "CAMPAIGN COMPLETE")), panelTitle);
                GUI.Label(new Rect(left, top + 90f, w, 26f), (TankGui.Ko ? $"격파 {kills}   |   레벨 {level}   |   골드 {gold}" : $"{kills} kills   |   Level {level}   |   Gold {gold}"), panelText);
                GUI.Label(new Rect(left, top + 120f, w, 26f), (TankGui.Ko ? $"피해 {damage}   |   장전 {fireInterval:0.00}초   |   최대 체력 {MaxHealth}" : $"Damage {damage}   |   Reload {fireInterval:0.00}s   |   Max HP {MaxHealth}"), smallText);
                GUI.Label(new Rect(left,top+182,w,28),StageReport(),smallText);
                GUI.Label(new Rect(left,top+210,w,25),BuildReport(),smallText);
                if (campaignResult)
                {
                    GUI.Label(new Rect(left, top + 253f, w, 25f), resultJourney, panelText);
                    if (firstEndlessUnlock)
                        GUI.Label(new Rect(left, top + 288f, w, 27f), L("무한 생존 해금!  ·  메인 메뉴 → 특수 작전", "Endless survival unlocked!  ·  Main menu → Operations"), goldText);
                }
                if (lastMedals >= 0) GUI.Label(new Rect(left, top + 150f, w, 26f), (TankGui.Ko ? $"메달 +{lastMedals}   (보유 {TankMeta.Medals})  ·  무기고에서 사용 가능" : $"+{lastMedals} medals   (total {TankMeta.Medals})  -  spend them in the Armory"), goldText);
                if (GUI.Button(new Rect(left + 40f, top + h - 70f, w - 80f, 42f), L("메인 메뉴  [Enter]", "Main menu  [Enter]"), overlayButton)) ContinueStage();
                return;
            }
            GUI.Label(new Rect(left, top + 14f, w, 32f), (TankGui.Ko ? $"스테이지 {campaignStage + 1} 완료" : $"STAGE {campaignStage + 1} CLEAR"), panelTitle);
            GUI.Label(new Rect(left, top + 48f, w, 22f), (TankGui.Ko ? $"정비반 수리 {Mathf.RoundToInt(StageClearRepair * 100)}%   |   체력 {health}/{MaxHealth}" : $"Field crew repaired {Mathf.RoundToInt(StageClearRepair * 100)}%   |   HP {health}/{MaxHealth}"), smallText);
            TankGui.Fill(new Rect(left + w / 2f - 140f, top + 74f, 280f, 24f), new Color(.12f, .1f, .04f, .9f));
            GUI.Label(new Rect(left + w / 2f - 140f, top + 74f, 280f, 24f),
                L($"골드 {gold}   ·   메달 +{lastMedals}", $"Gold {gold}   ·   Medals +{lastMedals}"), goldText);
            for (int i = 0; i < 3; i++)
            {
                int price = ShopPrice(i);
                GUI.enabled = gold >= price && (i != 0 || health < MaxHealth);
                if (GUI.Button(new Rect(left + 40f, top + 110f + i * 44f, w - 80f, 36f), $"[{i + 1}]  {(TankGui.Ko ? KoreanShop : ShopNames)[i]}   -   {price} G", overlayButton))
                    BuyShopItem(i);
                GUI.enabled = true;
            }
            GUI.Label(new Rect(left,top+399,w,23),StageReport(),smallText);
            GUI.Label(new Rect(left,top+426,w,23),BuildReport(),smallText);
            GUI.Label(new Rect(left, top + 248f, w, 22f), L("경로를 눌러 출발   ·   [4] 위험  /  [5] 안전", "Select a route to depart   ·   [4] Risky  /  [5] Safe"), smallText);
            for (int option = 0; option < 2; option++)
            {
                var routeRect = new Rect(left + 40f, top + 274f + option * 62f, w - 80f, 54f);
                TankGui.Fill(new Rect(routeRect.x - 4f, routeRect.y, 3f, routeRect.height), option == 0 ? new Color(.96f, .3f, .25f) : new Color(.4f, .9f, .6f));
                if (GUI.Button(routeRect, $"[{option + 4}]  {RouteSceneLabel(option)}   /   {OperationName(routeOperations[option])}\n{RouteDescription(option)}", overlayButton))
                    ChooseRoute(option);
            }
        }
    }
}
