using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System.Collections.Generic;
using TheLostRobotStory.Core;
using TheLostRobotStory.Render;
using TheLostRobotStory.Systems;
using TheLostRobotStory.World;

namespace TheLostRobotStory.Entities
{
    public class Player : Entity
    {

        // =====================================================
        // EVOLUTION
        // =====================================================

        public int EvolutionStage { get; private set; }

        // horizontal push from conveyor belts (px/s)
        public float ConveyorPush;

        // ---------- abilities from Haven (set by GameplayScene from the save flags)
        public bool CanWallJump;
        public bool CanTether;

        // ---------- workbench upgrades
        public int MeleeDamage = 1;
        public int ShotDamage = 1;
        public float DashCooldownTime = 0.8f;

        // ---------- wall clamps
        private int _wallSide;              // -1 wall on the left, 1 on the right, 0 none
        private float _wallTimer;           // short grace period after leaving a wall
        private float _wallJumpLock;        // input ignored briefly after kicking off
        private const float WallSlideSpeed = 110f;
        private const float WallJumpPush = 250f;

        public bool IsWallSliding { get; private set; }

        // ---------- mag-tether
        // anchor points in the current level (GameManager fills this in)
        public List<Vector2> Anchors = new();

        public Vector2? TetherAnchor { get; private set; }
        private float _ropeLength;
        private float _tetherCooldown;
        private const float TetherRange = 240f;
        private const float SwingForce = 520f;

        public event Action<Vector2> TetherAttached;
        public event Action<Vector2> WallJumped;

        // movement feel
        private const float GroundAcceleration = 1500f;
        private const float AirAcceleration = 950f;
        private const float GroundDeceleration = 2200f;
        private const float FallGravityMultiplier = 1.35f;   // snappier landings
        private const float ApexGravityMultiplier = 0.6f;    // brief hang at the top of a jump
        private const float JumpCutMultiplier = 0.45f;       // release SPACE early = smaller jump
        private bool _jumpHeld;
        private bool _jumpCut;
        private float _airTime;

        // visible body inside the 32x32 sprite frame (measured from player.png)
        private static Rectangle? _spriteBody;

        // =====================================================
        // EVENTS (used by GameplayScene for audio / feedback)
        // =====================================================

        public event Action Hurt;
        public event Action Died;

        // feedback hooks for dust puffs / sounds (position = feet)
        public event Action<Vector2> Jumped;
        public event Action<Vector2> Landed;
        public event Action<Vector2> Footstep;

        public Vector2 Feet => new Vector2(position.X + size.X / 2f, position.Y + size.Y);

        private float _stepTimer;
        private float _landingAirTime;

        // dash afterimages: where the sprite was, which frame, how faded
        private readonly List<(Rectangle Destination, Rectangle Source, SpriteEffects Flip, float Life)> _ghosts = new();
        private float _ghostTimer;
        private const float GhostLife = 0.22f;

        // True only on the frame a melee swing starts
        public bool AttackStarted { get; private set; }

        // =====================================================
        // DASH (unlocked at evolution stage 3)
        // =====================================================

        private float _dashTimer;
        private float _dashCooldownTimer;
        private const float DashDuration = 0.18f;
        private const float DashCooldown = 0.8f;
        private const float DashSpeed = 600f;

        public bool IsDashing => _dashTimer > 0;

        // =====================================================
        // PROCEDURAL ANIMATION (squash / stretch)
        // =====================================================

        private float _scaleX = 1f;
        private float _scaleY = 1f;
        private float _landSquash;
        private bool _wasGrounded;


        public bool HasShownShootMessage;

        public bool HasShownDoubleJumpMessage;



        // =====================================================
        // HEALTH
        // =====================================================

        public int MaxHealth = 3;

        public int Health = 3;




        // =====================================================
        // CHECKPOINT
        // =====================================================

        public Vector2 SpawnPoint;


        private int _checkpointEvolution;

        private int _checkpointMaxHealth;

        private int _checkpointHealth;




        // =====================================================
        // MOVEMENT
        // =====================================================

        public int FacingDirection = 1;


        private float _speed = 140f;

        private float _gravity = 1600f;

        private float _jumpForce = -800f;

        private float _maxFallSpeed = 700f;



        private bool _grounded;

        private bool _doubleJumpUsed;



        // the moving platform we were stood on last frame, if any
        private MovingPlatform _riding;





        // =====================================================
        // JUMP BUFFER / COYOTE TIME
        // =====================================================

        private float _coyoteTimer;

        private readonly float _coyoteTime = 0.15f;



        private float _jumpBufferTimer;

        private readonly float _jumpBufferTime = 0.15f;






        // =====================================================
        // ATTACK
        // =====================================================

        public bool IsAttacking;


        private float _attackTimer;

        private readonly float _attackCooldown = 0.3f;







        // =====================================================
        // DAMAGE
        // =====================================================

        private float _invincibleTimer;

        private readonly float _invincibleDuration = 1f;






        // =====================================================
        // ANIMATION
        // =====================================================

        private AnimationSystem _animation;







        // =====================================================
        // CONSTRUCTOR
        // =====================================================

        public Player(
            Vector2 startPosition)
        {

            position =
                startPosition;



            SpawnPoint =
                startPosition;



            size =
                new Vector2(
                    32,
                    32);



            velocity =
                Vector2.Zero;



            ApplySpriteBody();

            _animation =
                new AnimationSystem();

            SetupAnimations();




            _checkpointEvolution =
                EvolutionStage;



            _checkpointMaxHealth =
                MaxHealth;



            _checkpointHealth =
                Health;

        }








        // =====================================================
        // UPDATE
        // =====================================================

        public void Update(
            GameTime gameTime,
            InputManager input,
            List<Projectile> projectiles,
            List<Rectangle> solids,
            List<MovingPlatform> platforms)
        {

            float dt =
                (float)
                gameTime.ElapsedGameTime.TotalSeconds;




            HandleMovement(
                input,
                dt);

            HandleDash(
                input,
                dt);



            HandleJump(
                input,
                dt);

            HandleJumpCut(
                input);

            ApplyGravity(
                dt);

            HandleTether(
                input,
                dt);



            HandleShooting(
                input,
                projectiles);



            HandleAttack(
                input,
                dt);




            UpdateAnimationState(
                dt);

            _animation.Update(
                gameTime);





            if (_invincibleTimer > 0)
            {

                _invincibleTimer -= dt;

            }


        }











        private void UpdateEvolutionSprite()
        {
            // Reserved for animated sprites later
        }








        // =====================================================
        // MOVEMENT
        // =====================================================

        private void HandleMovement(
            InputManager input,
            float dt)
        {
            if (_wallJumpLock > 0)
            {
                _wallJumpLock -= dt;
                return;
            }

            // on the tether left/right pumps the swing instead of running
            if (TetherAnchor.HasValue)
            {
                if (input.Left()) { velocity.X -= SwingForce * dt; FacingDirection = -1; }
                if (input.Right()) { velocity.X += SwingForce * dt; FacingDirection = 1; }
                return;
            }

            float speed = GetSpeed();
            float target = 0f;

            if (input.Left())
            {
                target = -speed;
                FacingDirection = -1;
            }

            if (input.Right())
            {
                target = speed;
                FacingDirection = 1;
            }

            // accelerate toward the target speed instead of snapping to it
            float rate =
                target != 0f ? (_grounded ? GroundAcceleration : AirAcceleration) :
                (_grounded ? GroundDeceleration : AirAcceleration * 0.5f);

            if (velocity.X < target)
                velocity.X = Math.Min(target, velocity.X + rate * dt);
            else if (velocity.X > target)
                velocity.X = Math.Max(target, velocity.X - rate * dt);

            // position is applied in ApplyCollision
        }









        // =====================================================
        // SPEED BY EVOLUTION
        // =====================================================

        private float GetSpeed()
        {

            switch (EvolutionStage)
            {

                case 1:
                    return 146f;

                case 2:
                    return 152f;

                case 3:
                    return 158f;

                case 4:
                    return 170f;


                default:
                    return _speed;

            }

        }









        // =====================================================
        // JUMP SYSTEM
        // =====================================================

        private void HandleJump(
            InputManager input,
            float dt)
        {


            if (_grounded)
            {

                _coyoteTimer =
                    _coyoteTime;



                _doubleJumpUsed =
                    false;

            }
            else
            {

                _coyoteTimer -=
                    dt;

            }







            if (input.JumpPressed())
            {

                _jumpBufferTimer =
                    _jumpBufferTime;

            }
            else
            {

                _jumpBufferTimer -=
                    dt;

            }








            if (_wallTimer > 0)
                _wallTimer -= dt;

            // jumping while swinging lets go with a boost
            if (TetherAnchor.HasValue && _jumpBufferTimer > 0)
            {
                ReleaseTether();
                velocity.Y = Math.Min(velocity.Y, _jumpForce * 0.75f);
                _jumpBufferTimer = 0;
                _doubleJumpUsed = false;
                AudioManager.Play("double_jump");
                Jumped?.Invoke(Feet);
                return;
            }

            if (_jumpBufferTimer > 0)
            {
                // normal jump

                if (_coyoteTimer > 0)
                {

                    velocity.Y =
                        _jumpForce;



                    _grounded =
                        false;



                    _coyoteTimer =
                        0;

                    AudioManager.Play("jump");
                    Jumped?.Invoke(Feet);

                    _jumpCut = false;



                    _jumpBufferTimer =
                        0;

                }





                // wall jump: kick off away from the wall
                else if (CanWallJump && _wallTimer > 0 && _wallSide != 0)
                {
                    velocity.X = -_wallSide * WallJumpPush;
                    velocity.Y = _jumpForce * 0.92f;
                    FacingDirection = -_wallSide;
                    _wallJumpLock = 0.14f;
                    _wallTimer = 0;
                    _doubleJumpUsed = false;
                    _jumpCut = false;
                    _jumpBufferTimer = 0;
                    _animation.Restart("jump");
                    AudioManager.Play("wall_jump");
                    WallJumped?.Invoke(new Vector2(_wallSide > 0 ? Bounds.Right : Bounds.Left, Center.Y));
                }
                // double jump
                else if (EvolutionStage >= 1 &&
                        !_doubleJumpUsed)
                {

                    velocity.Y =
                        _jumpForce;



                    _doubleJumpUsed =
                        true;

                    _animation.Restart("jump");

                    AudioManager.Play("double_jump");
                    Jumped?.Invoke(Feet);

                    _jumpCut = false;



                    _jumpBufferTimer =
                        0;

                }

            }


        }








        // =====================================================
        // GRAVITY
        // =====================================================

        private new void ApplyGravity(float dt)
        {
            if (IsDashing)
            {
                velocity.Y = 0;
                return;
            }

            float multiplier = 1f;

            if (velocity.Y > 0)
                multiplier = FallGravityMultiplier;
            else if (_jumpHeld && Math.Abs(velocity.Y) < 90f)
                multiplier = ApexGravityMultiplier;

            velocity.Y += _gravity * multiplier * dt;

            // wall clamps: grip and slide slowly while touching a wall in the air
            IsWallSliding = false;

            if (CanWallJump && !_grounded && _wallSide != 0 && velocity.Y > 0 && !TetherAnchor.HasValue)
            {
                IsWallSliding = true;

                if (velocity.Y > WallSlideSpeed)
                    velocity.Y = WallSlideSpeed;
            }

            if (velocity.Y > _maxFallSpeed)
                velocity.Y = _maxFallSpeed;
        }

        // variable jump height: letting go of jump while rising cuts the jump short
        private void HandleJumpCut(InputManager input)
        {
            _jumpHeld = input.JumpHeld();

            if (_grounded)
                _jumpCut = false;

            if (!_jumpHeld && !_jumpCut && velocity.Y < -120f && !IsDashing)
            {
                velocity.Y *= JumpCutMultiplier;
                _jumpCut = true;
            }
        }
        // =====================================================
        // SHOOTING
        // =====================================================

        private void HandleShooting(
            InputManager input,
            List<Projectile> projectiles)
        {

            if (EvolutionStage < 2)
                return;



            if (input.ShootPressed())
            {

                Shoot(
                    projectiles);

            }

        }








        private void Shoot(
            List<Projectile> projectiles)
        {
            AudioManager.Play("shoot");

            int firstShot = projectiles.Count;


            Vector2 spawn =
                position +
                new Vector2(
                    size.X / 2,
                    size.Y / 2);





            // =============================
            // EVOLUTION 1
            // =============================

            if (EvolutionStage == 2)
            {

                projectiles.Add(
                    new Projectile(
                        spawn,
                        new Vector2(
                            FacingDirection,
                            0),
                        true));

            }





            // =============================
            // EVOLUTION 2+
            // =============================

            if (EvolutionStage >= 3)
            {

                projectiles.Add(
                    new Projectile(
                        spawn,
                        new Vector2(
                            FacingDirection,
                            0),
                        true));



                projectiles.Add(
                    new Projectile(
                        spawn,
                        new Vector2(
                            FacingDirection,
                            -0.25f),
                        true));



                projectiles.Add(
                    new Projectile(
                        spawn,
                        new Vector2(
                            FacingDirection,
                            0.25f),
                        true));

            }


            // capacitor upgrades make every bolt hit harder
            for (int i = firstShot; i < projectiles.Count; i++)
                projectiles[i].Damage = ShotDamage;
        }









        // =====================================================
        // ATTACK SYSTEM
        // =====================================================

        private void HandleAttack(
            InputManager input,
            float dt)
        {
            AttackStarted = false;


            if (_attackTimer > 0)
            {

                _attackTimer -=
                    dt;


                IsAttacking =
                    true;

            }
            else
            {

                IsAttacking =
                    false;

            }







            if (input.AttackPressed()
                &&
                _attackTimer <= 0)
            {

                _attackTimer =
                    _attackCooldown;

                AttackStarted = true;

                AudioManager.Play("attack");

            }

        }









        // =====================================================
        // ATTACK HITBOX
        // =====================================================

        public const int AttackReach = 54;

        public Rectangle AttackHitbox
        {
            get
            {
                if (!IsAttacking)
                    return Rectangle.Empty;

                int top = Bounds.Top - 6;
                int height = Bounds.Height + 10;

                return FacingDirection == 1
                    ? new Rectangle(Bounds.Right - 4, top, AttackReach, height)
                    : new Rectangle(Bounds.Left - AttackReach + 4, top, AttackReach, height);
            }
        }










        // =====================================================
        // SOLID COLLISION
        // =====================================================

        public void ApplyCollision(
    List<Rectangle> solids,
    float dt)
        {

            _grounded = false;



            // ==========================
            // HORIZONTAL
            // ==========================

            float moveX = velocity.X + ConveyorPush;

            position.X += moveX * dt;



            Rectangle bounds = Bounds;


            foreach (Rectangle tile in solids)
            {

                if (!bounds.Intersects(tile))
                    continue;



                if (moveX > 0)
                {
                    position.X =
                        tile.Left - size.X;
                }
                else if (moveX < 0)
                {
                    position.X =
                        tile.Right;
                }


                velocity.X = 0;


                bounds = Bounds;

            }






            // ==========================
            // VERTICAL
            // ==========================

            position.Y += velocity.Y * dt;



            bounds = Bounds;



            foreach (Rectangle tile in solids)
            {

                if (!bounds.Intersects(tile))
                    continue;



                if (velocity.Y > 0)
                {
                    // landing

                    position.Y =
                        tile.Top - size.Y;


                    _grounded = true;


                    _doubleJumpUsed = false;

                }


                else if (velocity.Y < 0)
                {
                    // ceiling

                    position.Y =
                        tile.Bottom;

                }


                velocity.Y = 0;


                bounds = Bounds;

            }

        
            // Gravity moves the player less than a pixel per frame while standing,
            // which rounds to "not touching" every few frames. Probe 1px below so
            // standing stays standing (this caused the run animation to restart).
            if (!_grounded && velocity.Y >= 0)
            {
                Rectangle probe = new Rectangle(Bounds.X, Bounds.Bottom, Bounds.Width, 1);

                foreach (Rectangle tile in solids)
                {
                    if (probe.Intersects(tile))
                    {
                        // snap the feet exactly onto the tile: otherwise gravity keeps
                        // sinking the position by a fraction of a pixel each frame and
                        // the sprite visibly shakes down/up when it rounds
                        position.Y = tile.Top - size.Y;
                        _grounded = true;
                        _doubleJumpUsed = false;
                        velocity.Y = 0;
                        break;
                    }
                }
            }
        
            DetectWall(solids);
        }









        // =====================================================
        // MOVING PLATFORM COLLISION
        // =====================================================

        public void ApplyPlatformCollision(
            List<MovingPlatform> platforms,
            float dt)
        {
            float feet = position.Y + size.Y;
            float lastFeet = feet - velocity.Y * dt;

            foreach (MovingPlatform platform in platforms)
            {
                if (!platform.CanStand)
                    continue;

                Rectangle top = platform.Bounds;

                if (position.X + size.X <= top.Left || position.X >= top.Right)
                    continue;

                // a platform going up has already moved this frame, so allow for that when checking
                // whether our feet were above it
                float allowance = 6f + Math.Max(0, -platform.Step.Y);

                if (velocity.Y < 0 || feet < top.Top - 1 || lastFeet > top.Top + allowance)
                    continue;

                position.Y = top.Top - size.Y;
                velocity.Y = 0;
                _grounded = true;
                _doubleJumpUsed = false;
                _riding = platform;

                platform.NotifyStoodOn();
                return;
            }

            _riding = null;
        }

        // runs right after the platforms move and before the player does, so we get carried
        // along with the platform first and then walk/jump from there. Doing it the other way round
        // made R-01 sink in, pop up and flicker between standing and falling.
        public void RideMovingPlatform(List<Rectangle> solids)
        {
            MovingPlatform platform = _riding;

            if (platform == null)
                return;

            if (!platform.CanStand || platform.Bounds.IsEmpty)
            {
                _riding = null;
                return;
            }

            Rectangle was = platform.Bounds;
            was.Offset(-platform.Step.X, -platform.Step.Y);

            bool onTop = position.X + size.X > was.Left && position.X < was.Right &&
                         Math.Abs(position.Y + size.Y - was.Top) <= 2f;

            if (!onTop)
            {
                _riding = null;
                return;
            }

            float oldX = position.X;
            position.X += platform.Step.X;

            // don't let the platform shove us into a wall, just let it slide out from under us
            foreach (Rectangle solid in solids)
            {
                if (Bounds.Intersects(solid))
                {
                    position.X = oldX;
                    break;
                }
            }

            position.Y = platform.Bounds.Top - size.Y;
            _grounded = true;
        }









        public void SetGrounded(
            bool value)
        {

            _grounded =
                value;



            if (value)
            {

                _doubleJumpUsed =
                    false;

            }

        }
        // =====================================================
        // EVOLUTION SYSTEM
        // =====================================================

        public void Evolve(
            int stage)
        {

            if (stage <= EvolutionStage)
                return;



            EvolutionStage =
                stage;



            // Save progression immediately

            SaveProgression();



            if (stage == 1)
            {

                HasShownShootMessage =
                    false;

            }



            if (stage == 2)
            {

                HasShownDoubleJumpMessage =
                    false;

            }

        }








        // =====================================================
        // FORCE SET EVOLUTION
        // USED WHEN CHANGING LEVEL
        // =====================================================

        public void SetEvolutionStage(
            int stage)
        {

            EvolutionStage =
                stage;



            SaveProgression();

        }










        // =====================================================
        // CHECKPOINT SYSTEM
        // =====================================================


        public void SaveCheckpoint()
        {


            SpawnPoint =
                position;




            SaveProgression();


        }








        // =====================================================
        // SAVE PLAYER PROGRESSION
        // =====================================================

        private void SaveProgression()
        {


            // Keep highest evolution

            if (EvolutionStage >
                _checkpointEvolution)
            {

                _checkpointEvolution =
                    EvolutionStage;

            }






            // Keep highest max health

            if (MaxHealth >
                _checkpointMaxHealth)
            {

                _checkpointMaxHealth =
                    MaxHealth;

            }







            // Keep health

            if (Health >
                _checkpointHealth)
            {

                _checkpointHealth =
                    Health;

            }


        }









        // =====================================================
        // RESPAWN
        // =====================================================

        public void RespawnAtCheckpoint()
        {
            _riding = null;
            _dashTimer = 0;
            _dashCooldownTimer = 0;



            position =
                SpawnPoint;



            velocity =
                Vector2.Zero;





            EvolutionStage =
                _checkpointEvolution;



            MaxHealth =
                _checkpointMaxHealth;



            Health =
                MaxHealth;





            _grounded =
                false;



            _doubleJumpUsed =
                false;



            _invincibleTimer =
                _invincibleDuration;


        }









        // =====================================================
        // HEALTH SYSTEM
        // =====================================================


        public void IncreaseHealth()
        {

            MaxHealth++;



            Health =
                MaxHealth;



            SaveProgression();

        }






        public void HealFull()
        {

            Health =
                MaxHealth;

        }









        // =====================================================
        // LEVEL TRANSITION SUPPORT
        // =====================================================


        public PlayerData GetPlayerData()
        {

            return new PlayerData
            {

                EvolutionStage =
                    EvolutionStage,


                Health =
                    Health,


                MaxHealth =
                    MaxHealth,


                HasShownShootMessage =
                    HasShownShootMessage,


                HasShownDoubleJumpMessage =
                    HasShownDoubleJumpMessage,


                SpawnPoint =
                    SpawnPoint

            };

        }





        // =====================================================
        // LOAD PLAYER DATA
        // =====================================================

        public void LoadPlayerData(
            PlayerData data)
        {

            EvolutionStage =
                data.EvolutionStage;


            Health =
                data.Health;


            MaxHealth =
                data.MaxHealth;


            HasShownShootMessage =
                data.HasShownShootMessage;


            HasShownDoubleJumpMessage =
                data.HasShownDoubleJumpMessage;


            SpawnPoint =
                data.SpawnPoint;


            UpdateEvolutionSprite();

        }
        // =====================================================
        // DAMAGE SYSTEM
        // =====================================================

        public void TakeDamage(
            int damage)
        {
            if (damage > 0 && _invincibleTimer <= 0 && !IsDashing)
                ReleaseTether();

            if (IsDashing)
                return;


            if (_invincibleTimer > 0)
                return;




            Health -=
                damage;



            if (Health < 0)
            {

                Health =
                    0;

            }





            _invincibleTimer =
                _invincibleDuration;




            // knockback

            velocity.Y =
                -350f;

            AudioManager.Play("hurt");

            Hurt?.Invoke();

        }








        // =====================================================
        // ENEMY COLLISION
        // =====================================================

        public void CheckEnemyCollision(
            List<Enemy> enemies)
        {
            if (IsDashing)
                return;


            if (_invincibleTimer > 0)
                return;





            foreach (Enemy enemy in enemies)
            {

                if (enemy.IsDead || enemy.Despawned || enemy.ContactDamage <= 0)
                    continue;





                if (PixelCollision.Overlaps(GetShape(), enemy.GetShape()))
                {


                    TakeDamage(enemy.ContactDamage);




                    if (position.X <
                       enemy.position.X)
                    {

                        velocity.X = -240f; // knockback (moves with collision, never into walls)

                    }
                    else
                    {

                        velocity.X = 240f;

                    }




                    break;

                }

            }

        }









        // =====================================================
        // DEATH SYSTEM
        // =====================================================

        public bool IsDead()
        {

            return Health <= 0;

        }








        public void CheckDeath()
        {

            if (Health <= 0)
            {
                Died?.Invoke();


                RespawnAtCheckpoint();

            }

        }









        // =====================================================
        // RESET
        // =====================================================

        public void ResetVelocity()
        {

            velocity =
                Vector2.Zero;

        }









        // =====================================================
        // DRAW
        // =====================================================

        public override void Draw(
            SpriteBatch spriteBatch)
        {
            // the rendered sheets carry their own colours per stage; only the old art gets tinted
            Color tint = Sheet != TextureManager.Player ? Color.White : Color.Lerp(Color.White, EvolutionTint(), 0.18f);

            // blink while invincible
            if (_invincibleTimer > 0 &&
                !IsDashing &&
                ((int)(_invincibleTimer * 20f) % 2 == 0))
            {
                tint *= 0.35f;
            }

            DrawTether(spriteBatch);

            SpriteEffects flip =
                DrawFlipped
                ? SpriteEffects.FlipHorizontally
                : SpriteEffects.None;

            // -------------------------------------------------
            // SPRITE SHEET (used automatically once player.png exists)
            // -------------------------------------------------
            if (TextureManager.Player != null &&
                _animation.CurrentFrame != Rectangle.Empty)
            {
                Rectangle frame = _animation.CurrentFrame;

                foreach (var ghost in _ghosts)
                {
                    float fade = ghost.Life / GhostLife;
                    spriteBatch.Draw(Sheet, ghost.Destination, ghost.Source, new Color(GlowColor) * (fade * 0.45f), 0f, Vector2.Zero, ghost.Flip, 0f);
                }

                // with the 2.5D renderer and a normal map, the lamps light R-01 like a 3D model
                Texture2D normals = NormalSheet;
                Renderer25D renderer = Renderer25D.Instance;

                if (normals != null && renderer != null && renderer.DrawingSprites)
                {
                    renderer.DrawWithNormals(spriteBatch, Sheet, normals, SpriteDestination(frame), frame, tint, flip);
                }
                else
                {
                    spriteBatch.Draw(
                        Sheet,
                        SpriteDestination(frame),
                        frame,
                        tint,
                        0f,
                        Vector2.Zero,
                        flip,
                        0f);
                }

                return;
            }

            // -------------------------------------------------
            // PLACEHOLDER ROBOT (no art yet)
            // -------------------------------------------------
            int w = (int)(size.X * _scaleX);
            int h = (int)(size.Y * _scaleY);

            Rectangle body = new Rectangle(
                (int)(position.X + (size.X - w) / 2f),
                (int)(position.Y + size.Y - h),
                w,
                h);

            // dash after-image
            if (IsDashing)
            {
                Rectangle ghost = body;
                ghost.X -= FacingDirection * 14;

                spriteBatch.Draw(
                    TextureManager.Pixel,
                    ghost,
                    Color.Gold * 0.35f);
            }

            spriteBatch.Draw(
                TextureManager.Pixel,
                body,
                IsAttacking ? Color.Orange * (tint.A / 255f) : tint);

            // antenna
            spriteBatch.Draw(
                TextureManager.Pixel,
                new Rectangle(body.Center.X - 1, body.Y - 6, 2, 6),
                Color.Gray * (tint.A / 255f));

            // eye shows facing direction
            int eyeX =
                FacingDirection == 1
                ? body.Right - 12
                : body.X + 4;

            spriteBatch.Draw(
                TextureManager.Pixel,
                new Rectangle(eyeX, body.Y + 8, 8, 6),
                _invincibleTimer > 0 ? Color.Red : Color.Cyan);

            // melee slash
            if (IsAttacking)
            {
                spriteBatch.Draw(
                    TextureManager.Pixel,
                    AttackHitbox,
                    Color.White * 0.25f);
            }
        }

        // =====================================================
        // LOOK: one rendered sheet per evolution stage and condition
        // =====================================================

        // glow colour of each stage (eyes, vents, slash), matches Tools/Generators/r01_blender.py
        private static readonly Vector3[] StageGlow =
        {
            new Vector3(0.1f, 0.85f, 1f), new Vector3(0.15f, 0.55f, 1f), new Vector3(0.1f, 1f, 0.75f),
            new Vector3(0.5f, 0.18f, 1f), new Vector3(1f, 0.1f, 0.28f)
        };

        public static Vector3 GlowOf(int stage) => StageGlow[Math.Clamp(stage, 0, StageGlow.Length - 1)];

        public Vector3 GlowColor => GlowOf(EvolutionStage);

        // 0 = full health, shiny; 1 = dented and scorched; 2 = falling apart
        public int Condition =>
            Health >= MaxHealth ? 0 :
            Health * 3 > MaxHealth ? 1 :
            2;

        // falls back to the original sheet if a variant is missing
        public Texture2D Sheet
        {
            get
            {
                int key = Math.Clamp(EvolutionStage, 0, 4) * 3 + Condition;

                if (key != _sheetKey)
                {
                    _sheetKey = key;
                    _sheet = TextureManager.Get($"Player/r01_s{key / 3}_c{key % 3}");
                }

                return _sheet ?? TextureManager.Player;
            }
        }

        private int _sheetKey = -1;
        private Texture2D _sheet;

        // matching normal map ("..._hd_n.png", same layout as the colour sheet), or null
        public Texture2D NormalSheet
        {
            get
            {
                Texture2D sheet = Sheet;

                if (sheet != _normalFor)
                {
                    _normalFor = sheet;
                    int key = Math.Clamp(EvolutionStage, 0, 4) * 3 + Condition;
                    _normalSheet = sheet == TextureManager.Player
                        ? TextureManager.Get("player_hd_n")
                        : TextureManager.Get($"Player/r01_s{key / 3}_c{key % 3}_hd_n");

                    // only use it if it lines up with the colour sheet
                    if (_normalSheet != null && (_normalSheet.Width != sheet.Width || _normalSheet.Height != sheet.Height))
                        _normalSheet = null;
                }

                return _normalSheet;
            }
        }

        private Texture2D _normalFor, _normalSheet;

        // R-01 faces the wall while he slides down it, whichever way the stick points
        private bool DrawFlipped =>
            _animState == "wallslide" && _wallSide != 0 ? _wallSide < 0 : FacingDirection == -1;

        private string _animState = "idle";

        private Color EvolutionTint()
        {
            switch (EvolutionStage)
            {
                case 1:
                    return Color.LightSkyBlue;

                case 2:
                    return Color.LightGreen;

                case 3:
                    return Color.Cyan;

                case 4:
                    return Color.Gold;

                default:
                    return Color.White;
            }
        }

        // =====================================================
        // DASH
        // =====================================================

        private void HandleDash(
            InputManager input,
            float dt)
        {
            if (_dashCooldownTimer > 0)
                _dashCooldownTimer -= dt;

            if (_dashTimer > 0)
            {
                _dashTimer -= dt;
                velocity.X = FacingDirection * DashSpeed;
                return;
            }

            if (EvolutionStage >= 4 &&
                _dashCooldownTimer <= 0 &&
                input.DashPressed())
            {
                _dashTimer = DashDuration;
                _dashCooldownTimer = DashCooldownTime;

                velocity.X = FacingDirection * DashSpeed;
                velocity.Y = 0;

                AudioManager.Play("dash");
            }
        }

        // =====================================================
        // ANIMATION
        // Rendered sheets (Textures/Player/r01_s*_c*_hd.png, player_hd.png): 96px frames,
        // 10 across, one animation per row:
        // 0 idle(8)  1 run(10)  2 jump(3)  3 fall(4)  4 attack(6)  5 dash(4)
        // 6 wallslide(2)  7 swing(4)  8 hurt(2)  9 land(2)
        // The old 32px player.png only has the first six rows with fewer frames; AddRow
        // trims to whatever the sheet actually has, and missing rows just aren't used.
        // =====================================================

        private void SetupAnimations()
        {
            AddRow("idle", 0, 8, 0.14f, true);
            AddRow("run", 1, 10, 0.066f, true);
            AddRow("jump", 2, 3, 0.09f, false);
            AddRow("fall", 3, 4, 0.1f, true);
            AddRow("attack", 4, 6, 0.05f, false);
            AddRow("dash", 5, 4, 0.05f, true);
            AddRow("wallslide", 6, 2, 0.15f, true);
            AddRow("swing", 7, 4, 0.14f, true);
            AddRow("hurt", 8, 2, 0.1f, false);
            AddRow("land", 9, 2, 0.06f, false);

            _animation.Play("idle");
        }

        // 1 for the old 32px sheet, 3 for the 96px rendered one (6 frames across either way).
        // Everything about R-01's size and position works in 32px units and divides by this.
        private static int SheetScale => Sprites.ScaleOf(TextureManager.Player);

        private void AddRow(
            string name,
            int row,
            int frameCount,
            float frameTime,
            bool loop)
        {
            int frameSize = 32 * SheetScale;
            Texture2D sheet = TextureManager.Player;

            // an older sheet may have fewer rows or frames than the rendered one
            if (sheet != null)
            {
                if ((row + 1) * frameSize > sheet.Height)
                    return;

                frameCount = Math.Min(frameCount, sheet.Width / frameSize);
            }

            List<Rectangle> frames = new();

            for (int i = 0; i < frameCount; i++)
            {
                frames.Add(new Rectangle(
                    i * frameSize,
                    row * frameSize,
                    frameSize,
                    frameSize));
            }

            _animation.AddAnimation(
                name,
                frames,
                frameTime,
                loop);
        }

        private void UpdateAnimationState(
            float dt)
        {
            string state;

            bool knockedBack = !_grounded && _invincibleTimer > _invincibleDuration - 0.3f;

            if (IsDashing)
                state = "dash";
            else if (IsAttacking)
                state = "attack";
            else if (knockedBack && _animation.Has("hurt"))
                state = "hurt";
            else if (TetherAnchor.HasValue && _animation.Has("swing"))
                state = "swing";
            else if (IsWallSliding && _animation.Has("wallslide"))
                state = "wallslide";
            else if (!_grounded && (_airTime > 0.08f || velocity.Y < -60f))
                state = velocity.Y < 0 ? "jump" : "fall";
            else if (Math.Abs(velocity.X) > 25f)
                state = "run";
            else if (_landSquash > 0f && _animation.Has("land"))
                state = "land";
            else
                state = "idle";

            if (_grounded && _airTime > 0f)
                _landingAirTime = _airTime;

            _airTime = _grounded ? 0f : _airTime + dt;

            // footsteps while running on the ground
            if (state == "run" && _grounded)
            {
                _stepTimer -= dt;

                if (_stepTimer <= 0f)
                {
                    _stepTimer = 0.3f;
                    Footstep?.Invoke(Feet);
                }
            }
            else
            {
                _stepTimer = 0.08f;
            }

            UpdateGhosts(dt);

            _animState = state;
            _animation.Play(state);

            // squash when landing, stretch while in the air
            if (_grounded && !_wasGrounded)
            {
                // only real landings, not stepping off a 1-pixel bump
                if (_landingAirTime > 0.18f)
                    Landed?.Invoke(Feet);

                _landSquash = 0.12f;
            }

            _wasGrounded = _grounded;

            if (_landSquash > 0)
            {
                _landSquash -= dt;
                _scaleX = 1.2f;
                _scaleY = 0.8f;
            }
            else if (!_grounded)
            {
                float stretch =
                    MathHelper.Clamp(
                        System.Math.Abs(velocity.Y) / 900f,
                        0f,
                        1f) * 0.15f;

                _scaleY = 1f + stretch;
                _scaleX = 1f - stretch * 0.6f;
            }
            else
            {
                _scaleX = MathHelper.Lerp(_scaleX, 1f, 0.3f);
                _scaleY = MathHelper.Lerp(_scaleY, 1f, 0.3f);
            }
        }

        // =====================================================
        // SAVE / LOAD
        // =====================================================

        // =====================================================
        // PIXEL SHAPE (matches what Draw puts on screen)
        // =====================================================

        public override SpriteShape GetShape()
        {
            if (TextureManager.Player == null || _animation.CurrentFrame == Rectangle.Empty)
                return SpriteShape.FromRect(Bounds);

            Rectangle frame = _animation.CurrentFrame;
            return SpriteShape.FromTexture(Sheet, frame, SpriteDestination(frame), DrawFlipped);
        }

        // =====================================================
        // SPRITE BODY
        // The robot only fills part of its 32x32 frame. The physics box is
        // sized to the visible pixels so R-01 touches walls and ledges with
        // its actual body, not with transparent padding.
        // =====================================================

        private void ApplySpriteBody()
        {
            Texture2D texture = TextureManager.Player;

            if (texture == null)
                return;

            if (_spriteBody == null)
            {
                bool[] mask = PixelCollision.Mask(texture);
                int left = 32, right = 0, top = 32, bottom = 0;

                int s = SheetScale, frame = 32 * s;

                // union of the idle and run frames (rows 0 and 1), measured in 32px units
                for (int y = 0; y < Math.Min(frame * 2, texture.Height); y++)
                {
                    for (int x = 0; x < texture.Width; x++)
                    {
                        if (!mask[y * texture.Width + x])
                            continue;

                        int fx = (x % frame) / s;
                        int fy = (y % frame) / s;

                        left = Math.Min(left, fx);
                        right = Math.Max(right, fx + 1);
                        top = Math.Min(top, fy);
                        bottom = Math.Max(bottom, fy + 1);
                    }
                }

                if (right <= left || bottom <= top)
                {
                    left = 0; right = 32; top = 0; bottom = 32;
                }

                _spriteBody = new Rectangle(left, top, right - left, bottom - top);
            }

            Rectangle body = _spriteBody.Value;

            // slightly narrower than the art so it never snags on corners
            size = new Vector2(Math.Max(10, body.Width - 2), Math.Max(16, body.Height - 1));
        }

        // where the 32x32 frame goes so the body sits exactly on the hitbox
        private Rectangle SpriteDestination(Rectangle frame)
        {
            Rectangle body = _spriteBody ?? new Rectangle(0, 0, frame.Width / SheetScale, frame.Height / SheetScale);

            int s = SheetScale;
            float bodyCentre = body.X + body.Width / 2f;

            if (DrawFlipped)
                bodyCentre = frame.Width / s - bodyCentre;

            int x = (int)Math.Round(position.X + size.X / 2f - bodyCentre);
            int y = (int)Math.Round(position.Y + size.Y - body.Bottom);

            return new Rectangle(x, y, frame.Width / s, frame.Height / s);
        }

        private void UpdateGhosts(float dt)
        {
            for (int i = _ghosts.Count - 1; i >= 0; i--)
            {
                var ghost = _ghosts[i];
                ghost.Life -= dt;

                if (ghost.Life <= 0f)
                    _ghosts.RemoveAt(i);
                else
                    _ghosts[i] = ghost;
            }

            if (!IsDashing || TextureManager.Player == null || _animation.CurrentFrame == Rectangle.Empty)
                return;

            _ghostTimer -= dt;

            if (_ghostTimer <= 0f)
            {
                _ghostTimer = 0.035f;

                Rectangle frame = _animation.CurrentFrame;
                SpriteEffects flip = FacingDirection == -1 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;

                _ghosts.Add((SpriteDestination(frame), frame, flip, GhostLife));
            }
        }

        // =====================================================
        // WALL CLAMPS
        // Checks one pixel either side for a wall while in the air.
        // =====================================================

        private void DetectWall(List<Rectangle> solids)
        {
            int side = 0;

            if (!_grounded)
            {
                Rectangle left = new Rectangle(Bounds.Left - 2, Bounds.Top + 4, 2, Bounds.Height - 8);
                Rectangle right = new Rectangle(Bounds.Right, Bounds.Top + 4, 2, Bounds.Height - 8);

                foreach (Rectangle tile in solids)
                {
                    if (tile.Intersects(left)) side = -1;
                    else if (tile.Intersects(right)) side = 1;

                    if (side != 0)
                        break;
                }
            }

            if (side != 0)
            {
                _wallSide = side;
                _wallTimer = 0.12f;
            }
            else if (_wallTimer <= 0)
            {
                _wallSide = 0;
            }
        }

        // =====================================================
        // MAG-TETHER
        // Latches onto the best anchor in range. While attached the rope keeps
        // R-01 within its length, so gravity turns into a swing.
        // =====================================================

        private void HandleTether(InputManager input, float dt)
        {
            if (_tetherCooldown > 0)
                _tetherCooldown -= dt;

            if (input.TetherPressed() && CanTether)
            {
                if (TetherAnchor.HasValue)
                    ReleaseTether();
                else if (_tetherCooldown <= 0)
                    TryAttach();
            }

            if (!TetherAnchor.HasValue)
                return;

            // reel in and out
            if (input.UpHeld()) _ropeLength = Math.Max(48f, _ropeLength - 150f * dt);
            if (input.DownHeld()) _ropeLength = Math.Min(TetherRange, _ropeLength + 150f * dt);

            // keep the next position on the rope's circle by fixing the velocity
            Vector2 anchor = TetherAnchor.Value;
            Vector2 next = Center + velocity * dt;
            Vector2 offset = next - anchor;
            float distance = offset.Length();

            if (distance > _ropeLength && distance > 0.001f)
            {
                Vector2 onCircle = anchor + offset / distance * _ropeLength;
                velocity = (onCircle - Center) / dt;

                // a little air drag so swings settle instead of growing forever
                velocity *= 0.998f;
            }

            if (velocity.LengthSquared() > 900f * 900f)
                velocity = Vector2.Normalize(velocity) * 900f;
        }

        private void TryAttach()
        {
            Vector2? best = null;
            float bestScore = float.MaxValue;

            foreach (Vector2 anchor in Anchors)
            {
                Vector2 to = anchor - Center;
                float distance = to.Length();

                // in range, above R-01 and with a clear line to it
                if (distance > TetherRange || to.Y > 8f)
                    continue;

                if (!Enemy.HasLineOfSight(Center, anchor))
                    continue;

                // prefer anchors in front of R-01
                float score = distance - (Math.Sign(to.X) == FacingDirection ? 60f : 0f);

                if (score < bestScore)
                {
                    bestScore = score;
                    best = anchor;
                }
            }

            if (!best.HasValue)
            {
                AudioManager.Play("block", 0.4f);
                _tetherCooldown = 0.25f;
                return;
            }

            TetherAnchor = best;
            _ropeLength = MathHelper.Clamp(Vector2.Distance(Center, best.Value), 48f, TetherRange);
            _doubleJumpUsed = false;

            AudioManager.Play("tether");
            TetherAttached?.Invoke(best.Value);
        }

        public void ReleaseTether()
        {
            if (!TetherAnchor.HasValue)
                return;

            TetherAnchor = null;
            _tetherCooldown = 0.2f;
            AudioManager.Play("tether_release", 0.6f);
        }

        // rope: a slightly sagging line of short segments, brighter near the hand
        private void DrawTether(SpriteBatch spriteBatch)
        {
            if (!TetherAnchor.HasValue)
                return;

            Vector2 hand = Center + new Vector2(FacingDirection * 4, -4);
            Vector2 anchor = TetherAnchor.Value;
            float slack = Math.Max(0f, _ropeLength - Vector2.Distance(hand, anchor)) * 0.5f;
            const int segments = 12;
            Vector2 previous = hand;

            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector2 point = Vector2.Lerp(hand, anchor, t);
                point.Y += (float)Math.Sin(t * Math.PI) * slack;

                Ui.Line(spriteBatch, previous, point, Color.Lerp(Theme.Info, Color.White, 0.3f * (1f - t)), 2f);
                previous = point;
            }

            Theme.Disc(spriteBatch, anchor, 4f, Theme.Info);
        }

        // =====================================================
        // UPGRADES (workbench)
        // =====================================================

        public void ApplyUpgrades(SaveData save)
        {
            MeleeDamage = 1 + save.UpgradeLevel("servo");
            ShotDamage = 1 + save.UpgradeLevel("capacitor");
            DashCooldownTime = 0.8f - 0.2f * save.UpgradeLevel("coolant");
        }

        // used when an area restarts: progress goes back to what it was on entry
        public void ResetProgress(int evolutionStage, int maxHealth)
        {
            EvolutionStage = evolutionStage;
            MaxHealth = maxHealth;
            Health = maxHealth;

            _checkpointEvolution = evolutionStage;
            _checkpointMaxHealth = maxHealth;
            _checkpointHealth = maxHealth;
        }

        public void RestoreFromSave(
            int evolutionStage,
            int maxHealth,
            Vector2 spawnPoint)
        {
            EvolutionStage = evolutionStage;
            MaxHealth = maxHealth;
            Health = maxHealth;
            SpawnPoint = spawnPoint;
            position = spawnPoint;
            velocity = Vector2.Zero;

            // make sure death/respawn keeps the loaded progress
            SaveProgression();
        }
    }
}
