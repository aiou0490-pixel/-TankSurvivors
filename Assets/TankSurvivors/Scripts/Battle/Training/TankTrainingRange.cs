using UnityEngine;

namespace TankSurvivors
{
    public sealed class TankTrainingRange : MonoBehaviour
    {
        internal const string SceneName = "TankTrainingRange";

        [SerializeField] private Transform driveGate;
        [SerializeField] private Collider stationaryTarget, movingTarget;
        [SerializeField] private Renderer stationaryFace, movingFace;
        [SerializeField] private float movingHalfWidth = 6f;

        private enum Lesson { Drive, Traverse, Elevate, Stationary, Moving, Free }
        private Lesson lesson;
        private float yawAtStart, elevationAtStart, clock, stationaryFlash, movingFlash;
        private Vector3 movingCenter;
        private MaterialPropertyBlock hitBlock;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly Color HitColor = new(1f, .85f, .22f);

        internal int Hits { get; private set; }

        private enum Drill { Idle, Running, Passed, TimedOut }
        private Drill drill;
        private float secondsLeft;
        private int attempt;
        private bool usedSkill, hitOnMove, leftGate, moving;
        private Vector3 lastPosition;
        private readonly HudLabel drillTitle = new();
        internal bool ShowChoices => lesson == Lesson.Free && drill != Drill.Running;
        internal bool ConfirmLaunch { get; set; }
        internal int MovingShot => drill == Drill.Running && moving ? attempt : 0;

        internal void StartDrill(Vector3 position)
        {
            if (!ShowChoices || ConfirmLaunch) return;
            drill = Drill.Running;
            secondsLeft = 30f;
            attempt++;
            lastPosition = position;
            leftGate = !AtGate(position);
            usedSkill = hitOnMove = moving = false;
        }

        internal void SkillUsed()
        {
            if (drill == Drill.Running) usedSkill = true;
        }

        private bool AtGate(Vector3 position)
        {
            var delta = position - driveGate.position;
            return delta.x * delta.x + delta.z * delta.z <= 2.6f * 2.6f;
        }

        private void TickDrill(float dt, Vector3 position)
        {
            var delta = position - lastPosition;
            lastPosition = position;
            moving = dt > 0f && delta.x * delta.x + delta.z * delta.z > dt * dt * .25f;
            secondsLeft = Mathf.Max(0f, secondsLeft - Time.unscaledDeltaTime);
            if (secondsLeft == 0f) drill = Drill.TimedOut;
            else if (!AtGate(position)) leftGate = true;
            else if (leftGate && usedSkill && hitOnMove) drill = Drill.Passed;
        }

        internal string Title
        {
            get
            {
                if (drill == Drill.Idle) return LessonTitle;
                if (drill == Drill.Passed) return TankGui.Ko ? "실전 코스 성공" : "Field drill complete";
                if (drill == Drill.TimedOut) return TankGui.Ko ? "실전 코스 시간 종료" : "Field drill timed out";
                int seconds = Mathf.CeilToInt(secondsLeft);
                if (drillTitle.Changed(HudLabel.Key(seconds, TankGui.Ko ? 1 : 0)))
                    drillTitle.Text = TankGui.Ko ? $"실전 코스  ·  남은 시간 {seconds}초" : $"Field drill  ·  {seconds}s left";
                return drillTitle.Text;
            }
        }

        private string LessonTitle => lesson switch
        {
            Lesson.Drive => (TankGui.Ko ? "1/5  게이트 통과" : "1/5  DRIVE THROUGH THE GATE"),
            Lesson.Traverse => (TankGui.Ko ? "2/5  포탑 회전" : "2/5  TURN THE TURRET"),
            Lesson.Elevate => (TankGui.Ko ? "3/5  각도 조절" : "3/5  ADJUST THE BARREL"),
            Lesson.Stationary => (TankGui.Ko ? "4/5  고정 표적" : "4/5  HIT THE FIXED TARGET"),
            Lesson.Moving => (TankGui.Ko ? "5/5  이동 표적" : "5/5  HIT THE MOVING TARGET"),
            _ => (TankGui.Ko ? "자유 연습" : "FREE PRACTICE")
        };

        private static int guideVersion = -1;
        private static bool guideKorean;
        private static readonly string[] instructions = new string[(int)Lesson.Free + 1];
        private static string controls;

        internal string Instruction
        {
            get
            {
                RefreshGuide();
                if (ConfirmLaunch) return TankGui.Ko ? "새 캠페인을 시작하면 기존 체크포인트를 덮어씁니다." : "Starting a new campaign replaces your checkpoint.";
                if (drill == Drill.TimedOut || drill == Drill.Passed)
                    return TankGui.Ko ? "다시 도전하거나 이 전차로 캠페인에 출격하세요." : "Retry the drill or deploy in this tank.";
                if (drill != Drill.Running) return instructions[(int)lesson];
                if (!usedSkill) return drillSkillGuide;
                if (!hitOnMove) return TankGui.Ko ? "전차를 움직이며 발사해 표적 하나를 맞히세요." : "Fire while driving and hit either target.";
                if (!leftGate) return TankGui.Ko ? "보급 게이트 밖으로 나간 뒤 다시 통과하세요." : "Leave the supply gate and drive back through it.";
                return TankGui.Ko ? "청록색 보급 게이트로 복귀하세요." : "Return to the teal supply gate.";
            }
        }
        private static string drillSkillGuide;
        internal static string ControlGuide { get { RefreshGuide(); return controls; } }

        private static void RefreshGuide()
        {
            bool ko = TankGui.Ko;
            if (guideVersion == TankBindings.Version && guideKorean == ko) return;
            guideVersion = TankBindings.Version;
            guideKorean = ko;
            string drive = $"{TankBindings.KeyName(TankAction.DriveForward)}/{TankBindings.KeyName(TankAction.DriveBack)}";
            string steer = $"{TankBindings.KeyName(TankAction.SteerLeft)}/{TankBindings.KeyName(TankAction.SteerRight)}";
            string turret = $"{TankBindings.KeyName(TankAction.TurretLeft)}/{TankBindings.KeyName(TankAction.TurretRight)}";
            string barrel = $"{TankBindings.KeyName(TankAction.GunUp)}/{TankBindings.KeyName(TankAction.GunDown)}";
            string fire = TankBindings.KeyName(TankAction.Fire);
            string skill = TankBindings.KeyName(TankAction.Skill);
            drillSkillGuide = ko ? $"[{skill}] 전차 스킬 사용 → 주행 사격 명중 → 보급 게이트 복귀" : $"[{skill}] Use tank skill, land a shot on the move, then return to the supply gate.";
            instructions[(int)Lesson.Drive] = ko ? $"{drive}로 전후진하고 {steer}로 방향을 틀어 게이트를 통과하세요."
                : $"Drive with {drive} and steer with {steer} through the gate.";
            instructions[(int)Lesson.Traverse] = ko ? $"{turret} 키로 포탑을 회전하세요." : $"Use {turret} to turn the turret.";
            instructions[(int)Lesson.Elevate] = ko ? $"{barrel} 키로 각도를 조절하세요." : $"Use {barrel} to adjust the barrel.";
            instructions[(int)Lesson.Stationary] = ko ? $"고정 표적을 조준하고 {fire} 키로 발사하세요." : $"Aim at the fixed target and press {fire}.";
            instructions[(int)Lesson.Moving] = ko ? $"이동 표적을 조준하고 {fire} 키로 발사하세요." : $"Lead the moving target and press {fire}.";
            instructions[(int)Lesson.Free] = ko ? "두 표적이 모두 활성화됩니다. 이동하며 연습해 보세요." : "Both targets stay available. Try firing on the move.";
            controls = ko ? $"{drive} 전후진  |  {steer} 선회  |  {turret} 포탑  |  {barrel} 각도  |  {fire} 발사  |  Enter 자유 연습  |  R 초기화  |  Esc 일시정지"
                : $"{drive} drive  |  {steer} steer  |  {turret} turret  |  {barrel} barrel  |  {fire} fire  |  Enter free practice  |  R reset  |  Esc pause";
        }

        internal bool HasGuide => drill == Drill.Running || lesson is Lesson.Drive or Lesson.Stationary or Lesson.Moving;

        internal Vector3 GuidePoint => drill == Drill.Running
            ? (usedSkill && hitOnMove ? driveGate.position + Vector3.up * 2.4f : stationaryTarget.bounds.center + Vector3.up * 2.2f)
            : lesson switch
        {
            Lesson.Drive => driveGate.position + Vector3.up * 2.4f,
            Lesson.Stationary => stationaryTarget.bounds.center + Vector3.up * 2.2f,
            Lesson.Moving => movingTarget.bounds.center + Vector3.up * 2.2f,
            _ => Vector3.zero
        };

        private void Awake()
        {
            movingCenter = movingTarget.transform.position;
            hitBlock = new MaterialPropertyBlock();
            hitBlock.SetColor(BaseColor, HitColor);
        }

        internal void ResetLessons()
        {
            lesson = Lesson.Drive;
            drill = Drill.Idle;
            ConfirmLaunch = false;
            Hits = 0;
            clock = stationaryFlash = movingFlash = 0f;
            stationaryFace.SetPropertyBlock(null);
            movingFace.SetPropertyBlock(null);
            movingTarget.transform.position = movingCenter;
        }

        internal void Tick(float dt, Vector3 position, float yaw, float elevation, bool skipLessons)
        {
            clock += dt;
            var track = Mathf.Sin(clock * .78f) * movingHalfWidth;
            movingTarget.transform.position = movingCenter + Vector3.right * track;
            Physics.SyncTransforms();
            UpdateHitFlash(ref stationaryFlash, stationaryFace, dt);
            UpdateHitFlash(ref movingFlash, movingFace, dt);

            if (skipLessons)
            {
                lesson = Lesson.Free;
                drill = Drill.Idle;
                return;
            }
            if (drill == Drill.Running)
            {
                TickDrill(dt, position);
                return;
            }

            switch (lesson)
            {
                case Lesson.Drive:
                    if (AtGate(position))
                    {
                        yawAtStart = yaw;
                        lesson = Lesson.Traverse;
                    }
                    break;
                case Lesson.Traverse:
                    if (Mathf.Abs(Mathf.DeltaAngle(yawAtStart, yaw)) >= 25f)
                    {
                        elevationAtStart = elevation;
                        lesson = Lesson.Elevate;
                    }
                    break;
                case Lesson.Elevate:
                    if (Mathf.Abs(elevation - elevationAtStart) >= 5f) lesson = Lesson.Stationary;
                    break;
            }
        }

        internal void RegisterHit(Collider target, int movingShot)
        {
            if (drill == Drill.Running && movingShot == attempt && (target == stationaryTarget || target == movingTarget))
                hitOnMove = true;
            if (target == stationaryTarget)
            {
                Hits++;
                stationaryFlash = .24f;
                stationaryFace.SetPropertyBlock(hitBlock);
                if (lesson == Lesson.Stationary) lesson = Lesson.Moving;
            }
            else if (target == movingTarget)
            {
                Hits++;
                movingFlash = .24f;
                movingFace.SetPropertyBlock(hitBlock);
                if (lesson == Lesson.Moving) lesson = Lesson.Free;
            }
        }

        private static void UpdateHitFlash(ref float timer, Renderer face, float dt)
        {
            if (timer <= 0f) return;
            timer -= dt;
            if (timer <= 0f) face.SetPropertyBlock(null);
        }
    }
}
