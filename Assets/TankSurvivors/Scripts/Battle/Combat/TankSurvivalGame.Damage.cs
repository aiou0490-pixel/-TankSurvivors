using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        private float hurtTimer;
        private float lastShieldBreak = float.NegativeInfinity;

        private float impactUntil,shakeUntil,bossIntroUntil,cardAt,stageDamage,nextTrackFx;
        private int stageHealing,bestChain;
        private TankCampaign.Stats? clearBuild;
        private (float damage, int healing, int combo) clearTotals;
        private DamageSource lastDamageSource;
        private void ResetFeedback() {
            impactUntil=shakeUntil=bossIntroUntil=cardAt=stageDamage=nextTrackFx=0;
            stageHealing = bestChain = 0;
            clearBuild = null;
            firstEndlessUnlock = false;
            resultBuildText = null;
            lastDamageSource = DamageSource.EnemyShell;
            lastShieldBreak = lastHitTime = float.NegativeInfinity;
            displayScale=PlayerPrefs.GetFloat("TankHUD.Scale",1);displayAlpha=PlayerPrefs.GetFloat("TankHUD.Alpha",1);
            reducedMotion=PlayerPrefs.GetInt("TankHUD.Motion")==1;
            if(PlayerPrefs.HasKey("TankHUD.Quality")) QualitySettings.SetQualityLevel(Mathf.Clamp(PlayerPrefs.GetInt("TankHUD.Quality"),0,QualitySettings.names.Length-1));
        }
        private Vector3 CameraImpulse(Quaternion rotation) {
            float t=Time.unscaledTime;
            if (reducedMotion || t >= shakeUntil) return Vector3.zero;
            return rotation * new Vector3(Mathf.Sin(t*91),Mathf.Cos(t*73),0)*Mathf.Clamp01((shakeUntil-t)*7)*.065f;
        }
        private int CountRecovery(int value)
        {
            if (stageCleared || value <= health) return value;
            stageHealing += value - health;
            if (trainingRange == null) TankEndgame.Metric(4, stageHealing);
            return value;
        }

        private bool firstEndlessUnlock;
        private string resultBuildText, resultStageText, resultJourney;
        private bool resultKorean;

        private void RefreshResultText()
        {
            if (resultBuildText != null && resultKorean == TankGui.Ko && (health <= 0 || clearBuild.HasValue)) return;
            resultKorean = TankGui.Ko;
            resultBuildText = FormatBuildReport();
            resultStageText = FormatStageReport();
            if (clearBuild.HasValue && FinalStage && !TankEndgame.Special)
                resultJourney = FormatJourney(clearBuild.Value);
        }

        private string BuildReport() { RefreshResultText(); return resultBuildText; }
        private string StageReport() { RefreshResultText(); return resultStageText; }

        private string FormatJourney(TankCampaign.Stats stats)
        {
            string Stop(int stage, string map, Route arrival)
            {
                if (string.IsNullOrEmpty(map)) return $"M{stage + 1} " + L("기록 없음", "unrecorded");
                string name = TankCampaign.Label(stage, map);
                return arrival switch
                {
                    Route.Hazard => name + L(" (위험)", " (risky)"),
                    Route.Calm => name + L(" (안전)", " (safe)"),
                    _ => name
                };
            }
            return Stop(0, stats.FirstMap, Route.Standard) + " → " + Stop(1, stats.SecondMap, (Route)stats.SecondRoute)
                + " → " + Stop(2, gameObject.scene.name, route);
        }

        private string FormatBuildReport()
        {
            var stats = clearBuild ?? CurrentStats;
            var names = new System.Collections.Generic.List<string>(3);
            int count = 0;
            for (int i = (int)UpgradeId.Count - 1; i >= 0; i--)
            {
                var id = (UpgradeId)i;
                bool acquired = (stats.Owned & Bit(id)) != 0 || (stats.Evolutions & (int)EvolutionOf(id)) != 0
                    || (id == UpgradeId.Mastery && stats.Skill > 0);
                if (!acquired) continue;
                count++;
                if (names.Count < 3) names.Add(id < UpgradeId.Dynamo ? UpgradeTitle(id) : SpecialText(id, false));
            }
            // Older checkpoints store combat stats but do not identify ordinary cards.
            string summary = count == 0
                ? L($"피해 {stats.Damage} · 포탄 {1 + 2 * stats.Multishot}발 · 장전 {stats.FireInterval:0.00}초",
                    $"DMG {stats.Damage} · {1 + 2 * stats.Multishot} shells · reload {stats.FireInterval:0.00}s") + $" · HP {BaseMaxHealth + stats.MaxHealthBonus}"
                : string.Join(" / ", names) + (count > names.Count ? $"  +{count - names.Count}" : "");
            return TankLoadout.Selected.Name + "   ·   " + summary;
        }

        private string FormatStageReport()
        {
            var totals = clearBuild.HasValue ? clearTotals : (damage: stageDamage, healing: stageHealing, combo: bestChain);
            string rank = clearBuild is { } entry
                ? (entry.Health > (BaseMaxHealth + entry.MaxHealthBonus) / 2 ? "S" : "A")
                : (totals.combo >= 5 ? "B" : "C");
            return L($"평가 {rank}   ·   가한 피해 {totals.damage:0}   ·   회복 {totals.healing}   ·   최대 연속 {totals.combo}",
                $"Rank {rank}   ·   Damage {totals.damage:0}   ·   Healing {totals.healing}   ·   Best combo {totals.combo}");
        }

        private enum DamageSource
        {
            EnemyShell, Artillery, EliteShell, TankRam, PmcRam, Train, Freight, Collapse, Fire,
            HeliBomb, HeliGun, PmcShell, NavalShell, NavalStrike, Missile, HeliZone, PmcZone, NavalZone
        }

        private static string DamageSourceLabel(DamageSource source) => source switch
        {
            DamageSource.Artillery => L("포병 전차 포탄", "Artillery shell"),
            DamageSource.EliteShell => L("정예 전차 포탄", "Elite tank shell"),
            DamageSource.TankRam => L("적 전차와 충돌", "Enemy tank collision"),
            DamageSource.PmcRam => L("PMC 전차와 충돌", "PMC tank collision"),
            DamageSource.Train => L("철도 건널목 열차 충돌", "Train at the rail crossing"),
            DamageSource.Freight => L("이동 화물과 충돌", "Moving freight collision"),
            DamageSource.Collapse => L("건물 붕괴", "Building collapse"),
            DamageSource.Fire => L("정유 시설 화재", "Refinery fire"),
            DamageSource.HeliBomb => L("헬기 폭격", "Helicopter bomb"),
            DamageSource.HeliGun => L("헬기 기관포", "Helicopter cannon"),
            DamageSource.PmcShell => L("PMC 전차 포격", "PMC tank shell"),
            DamageSource.NavalShell => L("전함 일제 사격", "Battleship broadside"),
            DamageSource.NavalStrike => L("전함 함포 포격", "Battleship bombardment"),
            DamageSource.Missile => L("구축함 미사일", "Destroyer missile"),
            DamageSource.HeliZone => L("헬기 위험 구역 폭격", "Helicopter area strike"),
            DamageSource.PmcZone => L("PMC 위험 구역 포격", "PMC area strike"),
            DamageSource.NavalZone => L("전함 위험 구역 포격", "Battleship area strike"),
            _ => L("적 전차 포탄", "Enemy tank shell")
        };

        private string RetryTip()
        {
            if (depotLost) return L("보급 기지로 향하는 전차를 먼저 막으세요.", "Engage the tanks heading for the supply depot first.");
            return lastDamageSource switch
            {
                DamageSource.Train => L("미니맵의 선로가 깜빡이면 열차가 지난 뒤 건너세요.", "When the track flashes on the minimap, wait for the train to pass."),
                DamageSource.Freight => L("크레인의 화물이 지나간 뒤 이동 경로를 가로지르세요.", "Let the suspended cargo swing past before crossing."),
                DamageSource.Collapse or DamageSource.Fire => L("주황색 위험 구역 밖으로 빠져나온 뒤 선회하세요.", "Drive clear of the orange hazard before turning."),
                DamageSource.TankRam or DamageSource.PmcRam => L("적 전차와 정면으로 마주치기 전에 옆으로 선회하세요.", "Turn aside before the enemy tank closes for a ram."),
                DamageSource.HeliZone or DamageSource.PmcZone or DamageSource.NavalZone or DamageSource.NavalStrike or DamageSource.HeliBomb =>
                    L("경고 원이 나타나면 가까운 가장자리로 빠져나가세요.", "When a warning circle appears, drive out across its nearest edge."),
                DamageSource.Missile or DamageSource.NavalShell => L("붉은 포탄 경고 방향을 확인하고 옆으로 이동하세요.", "Watch the red incoming-fire indicator and move across its path."),
                _ => L("붉은 포탄 경고가 뜨면 사선에서 벗어나며 재장전하세요.", "When the red incoming-fire indicator appears, move out of its path while reloading.")
            };
        }

        private void HurtPlayer(int amount, DamageSource source, bool collision = false)
        {
            if (health <= 0 || (!collision && (hurtTimer > 0f || elapsed < dashImmuneUntil))) return;
            if (elapsed < safeUntil || amount <= 0) return;
            unhitKills=0;
            if(TankEndgame.Current==TankEndgame.Mode.Crew && TankCrewLink.Connected && gunHP>0 && health>amount*2)gunHP=Mathf.Max(0,gunHP-amount*2);
            lastDamageSource = source;
            shakeUntil=Time.unscaledTime+.17f;
            health = Mathf.Max(0, health - Mathf.Max(1,Mathf.RoundToInt(amount * IncomingFactor)));
            if (health == 0 && Owned(UpgradeId.Phoenix) && !revived)
            {
                revived = true;
                health = (MaxHealth+1)/2;
                safeUntil = elapsed + 2f;
                PushEvent(L("불사조 · 부활","Phoenix · Revived"));
            }
            if (health > 0 && health <= MaxHealth*.15f && Owned(UpgradeId.Rescue) && elapsed >= rescueAt)
            {
                Heal(30);
                rescueAt = elapsed + 90;
                PushEvent(L("긴급 복구","Emergency repair"));
            }
            if (!collision)
            {
                hurtTimer = .48f;
                bool bombImpact = source is DamageSource.HeliBomb or DamageSource.EnemyShell or DamageSource.Artillery
                    or DamageSource.EliteShell or DamageSource.PmcShell or DamageSource.PmcZone
                    or DamageSource.HeliZone or DamageSource.NavalStrike or DamageSource.NavalZone or DamageSource.Missile;
                sound?.Play(bombImpact ? TankAudio.Sound.BombHurt : TankAudio.Sound.Hurt, .7f, 0f);
            }
            if (health > 0) return;

            resultBuildText = null;
            crewDown=TankEndgame.Current==TankEndgame.Mode.Crew && gunHP>0 && TankCrewLink.Connected;
            battleEffects.TankExplosion(tank.position + tank.up * .7f);
            tank.gameObject.SetActive(false);
            if (bombWarning != null) bombWarning.enabled = false;
        }

        private void DamageNeutralVehicle(Collider obstacle, int amount)
        {
            if (obstacle == null || !obstacle.TryGetComponent<TankNeutralVehicle>(out var vehicle)) return;
            var bounds = vehicle.CoverBounds;
            if (!vehicle.TakeHit(amount)) return;

            streetNavigation?.RefreshCover(bounds);
            battleEffects.TankExplosion(bounds.center);
        }

        private void RestoreNeutralVehicles()
        {
            foreach (var vehicle in neutralVehicles)
            {
                if (!vehicle.IsDestroyed) continue;
                vehicle.Restore();
                streetNavigation?.RefreshCover(vehicle.CoverBounds);
            }
        }

        private void DamageEnemy(Unit enemy, float amount, Vector3 knockbackDirection = default, float knockbackDistance = 0f,
            bool bombHit = false)
        {
            // Already destroyed this frame (e.g. a splash and a ricochet resolving on the same tank): ignore.
            if (enemy.Health <= 0f || enemy.Dying) return;
            if (enemy.Boss == BossKind.Battleship && navalPhase == NavalPhase.Inbound) return;
            if (bombHit)
            {
                var direction = Vector3.ProjectOnPlane(knockbackDirection, Vector3.up).normalized;
                battleEffects.ShellImpact(enemy.HitCenter, -direction, true);
            }
            if (enemy.Trait == Trait.Shield)
            {
                enemy.Trait = Trait.None;
                enemy.DisplayName = null;
                lastShieldBreak = enemy.LastHit = Time.time;
                sound?.PlayAt(TankAudio.Sound.ShieldBreak, enemy.HitCenter, .85f);
                if (knockbackDistance > 0f) ApplyEnemyKnockback(enemy, knockbackDirection, knockbackDistance, false);
                return;
            }
            bool critical=Random.value<.08f;
            float hit=amount*(Owned(UpgradeId.Overload)?1.7f:1f)*(critical?1.5f:1f);
            stageDamage+=Mathf.Min(enemy.Health,hit);
            enemy.Health-=hit;
            if(critical) {
                if(!reducedMotion) impactUntil=Time.unscaledTime+.045f;
                shakeUntil=Time.unscaledTime+.13f;
                PushEvent(L("치명타","Critical hit")+" "+Mathf.RoundToInt(hit));
            }
            enemy.LastHit = Time.time;
            lastHitTime = Time.time;
            if (enemy.Health > 0f)
            {
                if (knockbackDistance > 0f) ApplyEnemyKnockback(enemy, knockbackDirection, knockbackDistance, false);
                return;
            }

            enemy.Health = 0f;
            enemy.Dying = true;
            enemy.DeathTimer = .48f;
            enemy.BossDeathPending = enemy == activeBoss;
            var deathDirection = knockbackDirection.sqrMagnitude > .001f
                ? knockbackDirection : enemy.Body.position - tank.position;
            ApplyEnemyKnockback(enemy, deathDirection, Mathf.Max(1.1f, knockbackDistance), true);
            if (enemy.BossDeathPending) FinishBoss();
        }

        private void ApplyEnemyKnockback(Unit enemy, Vector3 direction, float distance, bool death)
        {
            direction = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            if (direction.sqrMagnitude < .001f) direction = Vector3.right;
            enemy.KnockbackVelocity += direction * (distance * 5f);
            enemy.KnockbackVelocity.y = Mathf.Max(enemy.KnockbackVelocity.y, death ? 2.5f : .85f);
            enemy.KnockbackVelocity = Vector3.ClampMagnitude(enemy.KnockbackVelocity, death ? 15f : 9f);
        }

        private void FinalizeEnemyDeath(Unit enemy)
        {
            pendingShiftCollisions.Remove(enemy);
            var rewardPosition = enemy.NavalSupport || enemy.Boss == BossKind.Battleship
                ? ClampToArena(enemy.Body.position, arenaLimit - 3f) : enemy.Body.position;
            RewardChain(enemy);
            GrantKillReward(rewardPosition, (enemy.Boss != BossKind.None ? 5 : enemy.Profile.Xp) + Mathf.Min(3,chain/3));
            if (enemy.Boss == BossKind.None && enemy.Role == EnemyRole.Elite)
            {
                SpawnPickup(rewardPosition + Vector3.right * 1.6f, false);
                SpawnPickup(rewardPosition - Vector3.right * 1.6f, false);
            }
            if (enemy.Boss != BossKind.None) DropBossLoot(rewardPosition);
            var deathPosition = enemy.Body.position;
            string victimName = UnitName(enemy);
            battleEffects.TankExplosion(deathPosition + Vector3.up * .15f);
            if (!enemy.Airborne && !enemy.NavalSupport && enemy.Boss != BossKind.Battleship)
                battleEffects.LeaveEmbers(OnFloor(deathPosition));
            enemyIndex.Remove(enemy, deathPosition);
            enemies.Remove(enemy);
            if (enemy.NavalSupport) RemoveHarborSupport(enemy);
            LongKill(enemy);
            kills++;
            PushKill(victimName);
            if (enemy.Boss == BossKind.None)
            {
                QueueVolatile(deathPosition);
                OnOperationKill(enemy, deathPosition);
            }
            ReleaseEnemy(enemy);

            bool defeatedBoss = enemy.BossDeathPending;
            if (defeatedBoss) CheckStageClear();
        }

        private void DamageEnemiesInBlast(Vector3 center, float radius, int amount)
        {
            blastTargets.Clear();
            foreach (var enemy in enemyIndex.Query(center, center, radius + MaxEnemyHitRadius))
            {
                if (enemy.Health <= 0f || enemy.Dying) continue;
                var offset = Vector3.ProjectOnPlane(enemy.HitCenter - center, Vector3.up);
                if (offset.sqrMagnitude > (radius + enemy.HitRadius) * (radius + enemy.HitRadius)) continue;
                if (TankBattlefield.LineBlocked(center + Vector3.up * .55f, enemy.HitCenter)) continue;
                blastTargets.Add(enemy);
            }
            foreach (var enemy in blastTargets)
            {
                var direction = Vector3.ProjectOnPlane(enemy.Body.position - center, Vector3.up).normalized;
                if (direction.sqrMagnitude < .001f) direction = Vector3.right;
                DamageEnemy(enemy, amount, direction, .75f, true);
            }
        }
    }
}
