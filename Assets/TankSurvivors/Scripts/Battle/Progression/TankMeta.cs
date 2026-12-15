using UnityEngine;

namespace TankSurvivors
{
    /// <summary>
    /// Persistent progression between runs: medals earned from each run, best records, and armory perks
    /// bought with medals in the main menu. Stored in PlayerPrefs.
    /// </summary>
    internal static class TankMeta
    {
        private const string Prefix = "TankSurvivors.Meta.";

        internal enum Perk { Hull, Loader, Crew, Prospector, Recovery, Mobility, Count }

        internal static int Medals
        {
            get => PlayerPrefs.GetInt(Prefix + "Medals", 0);
            private set => PlayerPrefs.SetInt(Prefix + "Medals", Mathf.Max(0, value));
        }

        internal static void Award(int amount){if(amount>0)Medals+=amount;}
        internal static void Refund(){
            int refund=0;
            for(var p=Perk.Hull;p<Perk.Count;p++){int n=Rank(p);refund+=(p==Perk.Crew?25:10)*n*(n+1)/2;PlayerPrefs.DeleteKey(Prefix+p);}
            Award(refund);PlayerPrefs.Save();
        }
        internal static int BestKills => PlayerPrefs.GetInt(Prefix + "BestKills", 0);
        internal static int BestStage => PlayerPrefs.GetInt(Prefix + "BestStage", 0);
        internal static int Clears => PlayerPrefs.GetInt(Prefix + "Clears", 0);
        internal static bool EndlessUnlocked => Clears > 0;

        internal static int Rank(Perk perk) => PlayerPrefs.GetInt(Prefix + perk, 0);
        internal static int MaxRank(Perk perk) => perk == Perk.Crew ? 2 : 5;
        internal static int Cost(Perk perk) => (Rank(perk) + 1) * (perk == Perk.Crew ? 25 : 10);

        internal static string Title(Perk perk) => perk switch
        {
            Perk.Recovery => TankGui.Ko?"야전 정비":"Field repairs",
            Perk.Mobility => TankGui.Ko?"변속기":"Transmission",
            Perk.Hull => (TankGui.Ko ? "차체 강화" : "Reinforced Hull"),
            Perk.Loader => (TankGui.Ko ? "숙련 장전수" : "Drilled Loaders"),
            Perk.Crew => (TankGui.Ko ? "베테랑 승무원" : "Veteran Crew"),
            _ => (TankGui.Ko ? "탐광자" : "Prospector")
        };

        internal static string Describe(Perk perk) => perk switch
        {
            Perk.Recovery => TankGui.Ko?"차체 1단계 필요 · 회복량 +1/단계":"Hull 1 required · +1 HP per heal per rank",
            Perk.Mobility => TankGui.Ko?"장전수 1단계 필요 · 속도 +3%/단계":"Loader 1 required · +3% top speed per rank",
            Perk.Hull => (TankGui.Ko ? "단계당 캠페인 시작 시 최대 체력 +10" : "+10 max HP per rank at the start of a campaign"),
            Perk.Loader => (TankGui.Ko ? "단계당 재장전 시간 -4%" : "-4% reload time per rank"),
            Perk.Crew => (TankGui.Ko ? "단계당 시작 강화 카드 +1" : "Start the campaign with +1 upgrade card per rank"),
            _ => (TankGui.Ko ? "단계당 시작 골드 +3" : "Start the campaign with +3 gold per rank")
        };

        internal static bool Unlocked(Perk perk)=>perk switch { Perk.Recovery=>Rank(Perk.Hull)>=1,Perk.Mobility=>Rank(Perk.Loader)>=1,_=>true };
        internal static bool Buy(Perk perk)
        {
            int cost = Cost(perk);
            if (!Unlocked(perk) || Rank(perk) >= MaxRank(perk) || Medals < cost) return false;
            Medals -= cost;
            PlayerPrefs.SetInt(Prefix + perk, Rank(perk) + 1);
            PlayerPrefs.Save();
            return true;
        }

        /// <summary>Banks medals for a finished attempt and updates the records. Returns the medals earned.</summary>
        internal static int RecordRun(int totalKills, int attemptKills, int stageReached, bool firstStageClear, bool finalStageCleared, int leftoverGold, bool completedCampaign)
        {
            int earned = attemptKills / 8 + (firstStageClear ? 4 : 0) + (finalStageCleared ? 25 + leftoverGold / 2 : 0);
            earned*=1+TankEndgame.Difficulty;
            Medals += earned;
            if (totalKills > BestKills) PlayerPrefs.SetInt(Prefix + "BestKills", totalKills);
            if (stageReached > BestStage) PlayerPrefs.SetInt(Prefix + "BestStage", stageReached);
            if (completedCampaign) PlayerPrefs.SetInt(Prefix + "Clears", Clears + 1);
            PlayerPrefs.Save();
            return earned;
        }
    }
}
