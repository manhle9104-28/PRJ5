using UnityEngine;
using Steelbond.Core;
using Steelbond.Combat;

namespace Steelbond.AI
{
    public enum AIDifficultyProfile
    {
        Rookie = 0,
        Contender = 1,
        Champion = 2
    }

    /// <summary>
    /// Tactical heavyweight boxer AI driving an opponent FighterController:
    /// - Dynamic boxing footwork (approaches pocket, circles left/right, retreats when CoreHeat > 75 or low stamina)
    /// - Guard reading (punishes HighGuard with BodyRip, punishes LowGuard with Head combos)
    /// - Fair heavy telegraphs before OverdriveHaymaker / Uppercut so player can read & slip
    /// - Limb self-preservation (protects damaged Head/TorsoCore, favors healthier punching arm)
    /// - Live toggleable IsTrainingDummy mode for free sparring & armor/voice combo testing
    /// </summary>
    [DisallowMultipleComponent]
    public class OpponentBoxerAI : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private FighterController selfFighter;
        [SerializeField] private FighterController targetFighter;

        [Header("Mode & Difficulty")]
        [SerializeField] private bool isTrainingDummy;
        [SerializeField] private AIDifficultyProfile difficulty = AIDifficultyProfile.Contender;

        [Header("Range & Rhythm Tuning")]
        [SerializeField] private float preferredPocketDistance = 1.36f;
        [SerializeField] private float retreatDistance = 2.65f;
        [SerializeField] private float overheatRetreatThreshold = 75f;

        private float _decisionTimer;
        private float _strafeDirection = 1f;
        private float _strafeSwitchTimer;
        private float _guardHoldTimer;
        private float _heavyTelegraphPauseTimer;
        private AttackType _telegraphedHeavyAttack;
        private BodyPartId _telegraphedTargetPart;
        private bool _hasTelegraphedHeavy;
        private bool _isCoolingRetreat;
        private float _dummyGuardTimer;
        private float _counterBreakerCooldown;

        public bool IsTrainingDummy
        {
            get => isTrainingDummy;
            set => SetTrainingDummy(value);
        }

        public AIDifficultyProfile Difficulty
        {
            get => difficulty;
            set => difficulty = value;
        }

        public FighterController SelfFighter => selfFighter;
        public FighterController TargetFighter => targetFighter;

        private void Awake()
        {
            if (selfFighter == null)
            {
                selfFighter = GetComponent<FighterController>();
            }
            // Migrate any pre-Wave-4 scene-serialized pocket distance to match slim physical glove reach!
            if (preferredPocketDistance > 1.65f) preferredPocketDistance = 1.36f;
        }

        private void Start()
        {
            ResolveFighters();
            _strafeSwitchTimer = Random.Range(1.4f, 2.8f);
            _decisionTimer = Random.Range(0.45f, 0.90f);
        }

        public void Bind(FighterController self, FighterController target)
        {
            selfFighter = self != null ? self : GetComponent<FighterController>();
            targetFighter = target;
            ResetTransientAIState();
        }

        public void SetTrainingDummy(bool dummyMode)
        {
            isTrainingDummy = dummyMode;
            ResetTransientAIState();
            if (selfFighter != null)
            {
                selfFighter.SetAIMoveInput(Vector2.zero);
                selfFighter.SetGuard(GuardState.None);
            }
        }

        public void ResetTransientAIState()
        {
            _hasTelegraphedHeavy = false;
            _heavyTelegraphPauseTimer = 0f;
            _guardHoldTimer = 0f;
            _isCoolingRetreat = false;
            _decisionTimer = 0.55f;
            _dummyGuardTimer = 2.5f;
            _counterBreakerCooldown = 0f;
        }

        private void Update()
        {
            ResolveFighters();
            if (selfFighter == null || selfFighter.IsPlayerControlled) return;

            if (!selfFighter.IsEnabled ||
                selfFighter.CurrentPhase != GameMatchPhase.Fighting ||
                selfFighter.IsKnockedDown ||
                selfFighter.IsStaggerLocked ||
                targetFighter == null ||
                targetFighter.IsKnockedDown)
            {
                if (selfFighter.IsStaggerLocked)
                {
                    _hasTelegraphedHeavy = false;
                    _heavyTelegraphPauseTimer = 0f;
                }
                selfFighter.SetAIMoveInput(Vector2.zero);
                if (!selfFighter.IsKnockedDown && !selfFighter.IsStaggerLocked)
                {
                    selfFighter.SetGuard(GuardState.None);
                }
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (isTrainingDummy)
            {
                UpdateTrainingDummy(dt);
                return;
            }

            UpdateHeavyweightBoxerAI(dt);
        }

        // ------------------------------------------------------------------
        // Training Dummy Mode (Safe Sparring & Combo Practice)
        // ------------------------------------------------------------------

        private void UpdateTrainingDummy(float dt)
        {
            float dist = HorizontalDistance(selfFighter.transform.position, targetFighter.transform.position);
            Vector2 move = Vector2.zero;

            // Gently step into comfortable striking range if player backs way across the ring
            if (dist > 3.1f)
            {
                move.y = 0.35f;
            }
            selfFighter.SetAIMoveInput(move);

            // Occasionally raise High/Low guard briefly so player can practice breaking guards
            _dummyGuardTimer -= dt;
            if (_dummyGuardTimer <= 0f)
            {
                if (selfFighter.CurrentGuard == GuardState.None)
                {
                    _dummyGuardTimer = Random.Range(1.4f, 2.2f);
                    selfFighter.SetGuard(Random.value > 0.45f ? GuardState.HighGuard : GuardState.LowGuard);
                }
                else
                {
                    _dummyGuardTimer = Random.Range(3.0f, 4.5f);
                    selfFighter.SetGuard(GuardState.None);
                }
            }
        }

        // ------------------------------------------------------------------
        // Active Heavyweight Boxer AI
        // ------------------------------------------------------------------

        private void UpdateHeavyweightBoxerAI(float dt)
        {
            RobotVitalsSnapshot myVitals = selfFighter.CurrentVitals;
            RobotVitalsSnapshot playerVitals = targetFighter.CurrentVitals;
            if (myVitals == null || playerVitals == null) return;

            float dist = HorizontalDistance(selfFighter.transform.position, targetFighter.transform.position);
            if (_counterBreakerCooldown > 0f) _counterBreakerCooldown -= dt;

            // 0. Opportunistic punish if player just got Guard Crushed or Counter-Broken!
            if ((targetFighter.IsGuardCrushed || targetFighter.IsCounterStaggered) &&
                !selfFighter.IsAttacking && !_hasTelegraphedHeavy && dist <= 1.80f && _decisionTimer <= 0.15f)
            {
                selfFighter.SetGuard(GuardState.None);
                selfFighter.QueueAttack(AttackType.RightCross, BodyPartId.Head);
                if (difficulty != AIDifficultyProfile.Rookie && myVitals.RightArm.CurrentIntegrity > 25f)
                {
                    selfFighter.QueueAttack(AttackType.LeftHook, BodyPartId.Head);
                }
                _decisionTimer = GetPostComboCooldown();
                return;
            }

            // 1. Fair Heavy Telegraph Commit Window
            if (_hasTelegraphedHeavy)
            {
                selfFighter.SetAIMoveInput(new Vector2(0f, dist > preferredPocketDistance ? 0.4f : 0f));
                _heavyTelegraphPauseTimer -= dt;
                if (_heavyTelegraphPauseTimer <= 0f)
                {
                    _hasTelegraphedHeavy = false;
                    selfFighter.SetGuard(GuardState.None);
                    selfFighter.QueueAttack(_telegraphedHeavyAttack, _telegraphedTargetPart);
                    _decisionTimer = GetPostComboCooldown();
                }
                return;
            }

            // 2. Thermal & Stamina Management (Back off cleanly when CoreHeat > 75!)
            if (myVitals.CoreHeat >= overheatRetreatThreshold || myVitals.Stamina < 18f)
            {
                _isCoolingRetreat = true;
            }
            else if (_isCoolingRetreat && myVitals.CoreHeat <= 48f && myVitals.Stamina >= 45f)
            {
                _isCoolingRetreat = false;
            }

            // 3. Periodic Lateral Strafe Direction Shifts
            _strafeSwitchTimer -= dt;
            if (_strafeSwitchTimer <= 0f)
            {
                _strafeSwitchTimer = Random.Range(1.2f, 2.7f);
                _strafeDirection = Random.value > 0.5f ? 1f : -1f;
            }

            // 4. Reactive Defense against Incoming Player Attacks
            if (_guardHoldTimer > 0f)
            {
                _guardHoldTimer -= dt;
                if (_guardHoldTimer <= 0f)
                {
                    selfFighter.SetGuard(GuardState.None);
                }
            }
            else if (targetFighter.IsInHeavyWindup && !selfFighter.IsAttacking && dist <= 1.72f && _counterBreakerCooldown <= 0f)
            {
                // Wave 5 Twin-Cities Counter-Breaker instinct: occasionally interrupt player's heavy shoulder pull with a crisp Jab!
                float cbChance = difficulty == AIDifficultyProfile.Champion ? 0.42f
                    : (difficulty == AIDifficultyProfile.Contender ? 0.25f : 0.10f);
                _counterBreakerCooldown = 1.6f;
                if (myVitals.LeftArm.CurrentIntegrity > 25f && Random.value < cbChance)
                {
                    selfFighter.SetGuard(GuardState.None);
                    selfFighter.QueueAttack(AttackType.LeftJab, BodyPartId.Head);
                    _decisionTimer = GetPostComboCooldown() * 0.8f;
                }
                else
                {
                    TryReactDefensivelyToPlayer(myVitals);
                }
            }
            else if (targetFighter.IsAttacking && targetFighter.CurrentAttackPhase == AttackMotionPhase.Telegraph && dist < 2.65f)
            {
                TryReactDefensivelyToPlayer(myVitals);
            }

            // 5. Footwork & Pocket Positioning
            Vector2 moveInput = Vector2.zero;
            if (_isCoolingRetreat)
            {
                // Retreat to safe venting distance and guard vulnerable limbs
                if (dist < retreatDistance)
                {
                    moveInput.y = -0.85f;
                }
                moveInput.x = _strafeDirection * 0.65f;

                if (_guardHoldTimer <= 0f)
                {
                    GuardState protectGuard = myVitals.TorsoCore.CurrentIntegrity < myVitals.Head.CurrentIntegrity
                        ? GuardState.LowGuard
                        : GuardState.HighGuard;
                    selfFighter.SetGuard(protectGuard);
                    _guardHoldTimer = 0.75f;
                }

                selfFighter.SetAIMoveInput(moveInput);
                return;
            }

            if (dist > preferredPocketDistance + 0.22f)
            {
                moveInput.y = 0.92f;
                moveInput.x = _strafeDirection * 0.30f;
            }
            else if (dist < preferredPocketDistance - 0.28f)
            {
                moveInput.y = -0.35f;
                moveInput.x = _strafeDirection * 0.72f;
            }
            else
            {
                // Inside physical glove-reach pocket: crisp lateral circling
                moveInput.y = 0.12f;
                moveInput.x = _strafeDirection * 0.58f;
            }
            selfFighter.SetAIMoveInput(moveInput);

            // 6. Offensive Combo & Guard-Reading Decision Clock (strictly within real physical glove/kick reach!)
            _decisionTimer -= dt;
            if (_decisionTimer > 0f || selfFighter.IsAttacking) return;

            if (dist <= 1.72f)
            {
                ChooseAndLaunchOffense(myVitals, playerVitals, dist);
            }
            else
            {
                // Keep pressure stepping into real striking range
                _decisionTimer = 0.20f;
            }
        }

        private void TryReactDefensivelyToPlayer(RobotVitalsSnapshot myVitals)
        {
            float defenseChance = difficulty == AIDifficultyProfile.Champion ? 0.66f
                : (difficulty == AIDifficultyProfile.Contender ? 0.48f : 0.28f);

            AttackType incoming = targetFighter.CurrentAttackType;
            bool incomingIsPowerHead = incoming == AttackType.RightCross || incoming == AttackType.LeftHook ||
                                       incoming == AttackType.RightHook || incoming == AttackType.Uppercut ||
                                       incoming == AttackType.OverdriveHaymaker || incoming == AttackType.RoundhouseKick;

            // Wave 13 Real-Boxing HighGuard Discipline: protect exposed chin against power head strikes!
            if (incomingIsPowerHead && selfFighter.IsChinExposedInDanger)
            {
                defenseChance += 0.18f;
            }

            // Defend more carefully when Head or TorsoCore is damaged
            if (myVitals.Head.CurrentIntegrity < 55f || myVitals.TorsoCore.CurrentIntegrity < 45f)
            {
                defenseChance += 0.16f;
            }

            if (Random.value > Mathf.Clamp(defenseChance, 0f, 0.88f)) return;
            bool incomingIsLow = incoming == AttackType.BodyRip ||
                                 incoming == AttackType.LowLegKick ||
                                 incoming == AttackType.FrontPushKick ||
                                 incoming == AttackType.KneeStrike;

            // Occasional slip against heavy punches on Contender/Champion
            float slipChance = difficulty == AIDifficultyProfile.Champion ? 0.28f
                : (difficulty == AIDifficultyProfile.Contender ? 0.14f : 0.04f);
            if (!incomingIsLow && myVitals.Legs.CurrentIntegrity > 45f && Random.value < slipChance)
            {
                selfFighter.SetGuard(Random.value > 0.5f ? GuardState.SlipLeft : GuardState.SlipRight);
                return;
            }

            GuardState desiredGuard = incomingIsLow ? GuardState.LowGuard : GuardState.HighGuard;
            selfFighter.SetGuard(desiredGuard);
            _guardHoldTimer = Random.Range(0.45f, 0.85f);
        }

        private void ChooseAndLaunchOffense(RobotVitalsSnapshot myVitals, RobotVitalsSnapshot playerVitals, float dist)
        {
            selfFighter.SetGuard(GuardState.None);

            GuardState playerGuard = targetFighter.CurrentGuard;
            bool leftArmWeak = myVitals.LeftArm.CurrentIntegrity < 22f;
            bool rightArmWeak = myVitals.RightArm.CurrentIntegrity < 22f;
            bool legsHealthyForKicks = myVitals.Legs.CurrentIntegrity > 32f;
            bool onOilWithWeakLegs = selfFighter.CurrentHazard == ArenaHazardMode.OilSlick && myVitals.Legs.CurrentIntegrity < 45f;

            // Read Player's Guard:
            // - If player's GuardStability is cracked (<= 55%), lean into heavy shoulder-pull strikes to force Guard Crush!
            if ((playerGuard == GuardState.HighGuard || playerGuard == GuardState.LowGuard) &&
                playerVitals.GuardStability <= 55f && !rightArmWeak && Random.value < 0.58f)
            {
                AttackType breaker = playerGuard == GuardState.HighGuard ? AttackType.BodyRip : AttackType.RightHook;
                selfFighter.QueueAttack(breaker, playerGuard == GuardState.HighGuard ? BodyPartId.TorsoCore : BodyPartId.Head);
                _decisionTimer = GetPostComboCooldown();
                return;
            }

            // - If player holds HighGuard -> punish Legs / TorsoCore with LowLegKick, KneeStrike, or BodyRip!
            if (playerGuard == GuardState.HighGuard)
            {
                if (legsHealthyForKicks && !onOilWithWeakLegs && Random.value < 0.52f)
                {
                    if (dist <= 1.32f && Random.value < 0.45f)
                    {
                        selfFighter.QueueAttack(AttackType.KneeStrike, BodyPartId.TorsoCore);
                    }
                    else
                    {
                        selfFighter.QueueAttack(AttackType.LowLegKick, BodyPartId.Legs);
                    }
                }
                else if (!leftArmWeak)
                {
                    selfFighter.QueueAttack(AttackType.BodyRip, BodyPartId.TorsoCore);
                    if (Random.value < 0.55f && !rightArmWeak)
                    {
                        selfFighter.QueueAttack(AttackType.RightHook, BodyPartId.Head);
                    }
                }
                else
                {
                    selfFighter.QueueAttack(AttackType.RightCross, BodyPartId.TorsoCore);
                }
                _decisionTimer = GetPostComboCooldown();
                return;
            }

            // - If player holds LowGuard -> punish Head with Uppercut, RoundhouseKick, or 1-2!
            if (playerGuard == GuardState.LowGuard)
            {
                if (legsHealthyForKicks && !onOilWithWeakLegs && Random.value < 0.32f)
                {
                    BeginFairHeavyTelegraph(AttackType.RoundhouseKick, BodyPartId.Head, 0.34f);
                }
                else if (!rightArmWeak && Random.value < 0.45f)
                {
                    BeginFairHeavyTelegraph(AttackType.Uppercut, BodyPartId.Head, 0.30f);
                }
                else
                {
                    selfFighter.QueueAttack(AttackType.LeftJab, BodyPartId.Head);
                    if (!rightArmWeak) selfFighter.QueueAttack(AttackType.RightCross, BodyPartId.Head);
                    _decisionTimer = GetPostComboCooldown();
                }
                return;
            }

            // - Close-quarters clinch range -> fire KneeStrike or Spartan FrontPushKick to create space!
            if (legsHealthyForKicks && !onOilWithWeakLegs && dist <= 1.18f && Random.value < 0.40f)
            {
                AttackType closeKick = Random.value < 0.55f ? AttackType.KneeStrike : AttackType.FrontPushKick;
                selfFighter.QueueAttack(closeKick, BodyPartId.TorsoCore);
                _decisionTimer = GetPostComboCooldown();
                return;
            }

            // - Long kick range (1.52m..1.72m) -> poke with FrontPushKick or LowLegKick!
            if (legsHealthyForKicks && !onOilWithWeakLegs && dist > 1.52f)
            {
                AttackType longKick = Random.value < 0.55f ? AttackType.FrontPushKick : AttackType.LowLegKick;
                selfFighter.QueueAttack(longKick, longKick == AttackType.LowLegKick ? BodyPartId.Legs : BodyPartId.TorsoCore);
                _decisionTimer = GetPostComboCooldown();
                return;
            }

            // - Open exchange: mix jabs, crosses, body rips, hooks, kicks, and fairly telegraphed heavies!
            float roll = Random.value;

            // Telegraphed Overdrive Haymaker when charged & footing is safe
            if (!onOilWithWeakLegs && !rightArmWeak && myVitals.OverdriveCharge >= 60f && myVitals.CoreHeat < 62f && roll < 0.20f)
            {
                BodyPartId target = playerVitals.TorsoCore.CurrentIntegrity < playerVitals.Head.CurrentIntegrity
                    ? BodyPartId.TorsoCore
                    : BodyPartId.Head;
                BeginFairHeavyTelegraph(AttackType.OverdriveHaymaker, target, 0.38f);
                return;
            }

            // Classic 1-2 Jab -> Cross (chaining into LowLegKick or LeftHook!)
            if (roll < 0.44f)
            {
                if (!leftArmWeak) selfFighter.QueueAttack(AttackType.LeftJab, BodyPartId.Head);
                if (!rightArmWeak) selfFighter.QueueAttack(AttackType.RightCross, BodyPartId.Head);
                if (difficulty != AIDifficultyProfile.Rookie && Random.value < 0.45f)
                {
                    if (legsHealthyForKicks && !onOilWithWeakLegs && Random.value < 0.55f)
                    {
                        selfFighter.QueueAttack(AttackType.LowLegKick, BodyPartId.Legs);
                    }
                    else if (!leftArmWeak)
                    {
                        selfFighter.QueueAttack(AttackType.LeftHook, BodyPartId.RightArm);
                    }
                }
            }
            // Body-Head or Kick Mixup
            else if (roll < 0.72f)
            {
                if (legsHealthyForKicks && !onOilWithWeakLegs && Random.value < 0.48f)
                {
                    selfFighter.QueueAttack(AttackType.LowLegKick, BodyPartId.Legs);
                    if (!rightArmWeak && Random.value < 0.50f)
                    {
                        selfFighter.QueueAttack(AttackType.RightCross, BodyPartId.Head);
                    }
                }
                else
                {
                    BodyPartId lowTarget = playerVitals.Legs.CurrentIntegrity < 50f ? BodyPartId.Legs : BodyPartId.TorsoCore;
                    selfFighter.QueueAttack(AttackType.BodyRip, lowTarget);
                    if (!rightArmWeak && Random.value < 0.65f)
                    {
                        selfFighter.QueueAttack(AttackType.RightHook, BodyPartId.Head);
                    }
                }
            }
            // Fairly Telegraphed High Kick or Uppercut
            else if (!onOilWithWeakLegs && roll < 0.88f)
            {
                if (legsHealthyForKicks && Random.value < 0.50f)
                {
                    BeginFairHeavyTelegraph(AttackType.RoundhouseKick, BodyPartId.Head, 0.34f);
                }
                else if (!rightArmWeak)
                {
                    BeginFairHeavyTelegraph(AttackType.Uppercut, BodyPartId.Head, 0.30f);
                }
                else
                {
                    selfFighter.QueueAttack(AttackType.FrontPushKick, BodyPartId.TorsoCore);
                    _decisionTimer = GetPostComboCooldown();
                }
                return;
            }
            // Quick limb-targeting check or push-kick
            else
            {
                if (legsHealthyForKicks && !onOilWithWeakLegs && Random.value < 0.45f)
                {
                    selfFighter.QueueAttack(AttackType.FrontPushKick, BodyPartId.TorsoCore);
                }
                else
                {
                    AttackType strike = rightArmWeak ? AttackType.LeftHook : AttackType.RightHook;
                    BodyPartId limbTarget = playerVitals.RightArm.CurrentIntegrity < 60f ? BodyPartId.RightArm : BodyPartId.Head;
                    selfFighter.QueueAttack(strike, limbTarget);
                }
            }

            _decisionTimer = GetPostComboCooldown();
        }

        private void BeginFairHeavyTelegraph(AttackType heavyAttack, BodyPartId targetPart, float pauseSeconds)
        {
            _hasTelegraphedHeavy = true;
            _telegraphedHeavyAttack = heavyAttack;
            _telegraphedTargetPart = targetPart;
            _heavyTelegraphPauseTimer = pauseSeconds;
            // Brief coiled guard visual tell before unleashing heavy blow
            selfFighter.SetGuard(GuardState.HighGuard);
        }

        private float GetPostComboCooldown()
        {
            switch (difficulty)
            {
                case AIDifficultyProfile.Rookie: return Random.Range(1.25f, 1.95f);
                case AIDifficultyProfile.Champion: return Random.Range(0.55f, 1.05f);
                case AIDifficultyProfile.Contender:
                default: return Random.Range(0.82f, 1.42f);
            }
        }

        private void ResolveFighters()
        {
            if (selfFighter == null)
            {
                selfFighter = GetComponent<FighterController>();
            }
            if (targetFighter == null && selfFighter != null)
            {
                targetFighter = selfFighter.Opponent;
            }
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
