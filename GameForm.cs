using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace FlappyDoom
{
    public sealed class GameForm : Form
    {
        // --- MANTIKSAL TUVAL VE 0.8x KALİBRE FİZİK SABİTLERİ ---
        private const float LOGICAL_WIDTH = 900f;
        private const float LOGICAL_HEIGHT = 600f;
        private const float GROUND_HEIGHT = 54f;

        private const float JUMP_IMPULSE = -335f;
        private const float GRAVITY = 980f;
        private const float MAX_FALL_SPEED = 460f;
        private const float PIPE_GAP = 175f;
        private const float PLAYER_RADIUS = 17f;

        private const float BASE_SCROLL_SPEED = 235f;
        private const float PIPE_WIDTH = 72f;
        private const float PIPE_SPAWN_INTERVAL = 1.95f;

        private const float BLAST_COST = 35f;
        private const float ENERGY_REGEN = 11.5f;
        private const float ENERGY_REFUND = 25f;
        private const int WIN_SCORE = 100;
        private const float TRANSITION_DURATION = 3.5f;
        private const int GAUNTLET_COST = 20;
        private const int GAUNTLET_DUST_COUNT = 5;

        private enum GameState
        {
            Start,
            Playing,
            GameOver,
            Win
        }

        private sealed class BattleworldDomain
        {
            public int Id;
            public string Name;
            public string ShortName;
            public string Ruler;
            public Color[] SkyStops;
            public Color CloudColor;
            public Color GroundTop;
            public Color GroundBot;
            public Color GroundTrim;
            public Color BorderColor;
        }

        private sealed class PipeEntity
        {
            public float X;
            public float Width;
            public float GapY;
            public float BaseGapY;
            public float GapHeight;
            public bool Passed;
            public bool BarrierAlive;
            public bool Oscillates;
            public float OscPhase;
            public float OscAmp;
            public float OscSpeed;
            public bool Dusted;
        }

        private sealed class DroneEntity
        {
            public float X;
            public float Y;
            public float BaseY;
            public float Radius;
            public float Speed;
            public float Phase;
        }

        private sealed class ProjectileEntity
        {
            public float X;
            public float Y;
            public float Vx;
            public float Radius;
            public readonly List<PointF> Trail = new List<PointF>();
        }

        private sealed class ParticleEntity
        {
            public float X;
            public float Y;
            public float Vx;
            public float Vy;
            public float GravityScale;
            public float Size;
            public Color Color;
            public float Life;
            public float MaxLife;
            public bool Shard;
            public float Rot;
            public float Vrot;
        }

        private sealed class FloatingTextEntity
        {
            public float X;
            public float Y;
            public string Text;
            public Color Color;
            public float Vy;
            public float Life;
            public float MaxLife;
        }

        private sealed class CloudEntity
        {
            public float X;
            public float Y;
            public float W;
            public float H;
            public float Speed;
        }

        private sealed class EmberEntity
        {
            public float X;
            public float Y;
            public float Size;
            public float Vx;
            public float Vy;
            public float Phase;
        }

        private sealed class BorderPylonEntity
        {
            public float X;
            public int ZoneIndex;
        }

        // --- ALANLAR ---
        private readonly SoundEngine _sound = new SoundEngine();
        private readonly BattleworldDomain[] _domains;
        private readonly Random _rng = new Random();
        private readonly Timer _frameTimer = new Timer();
        private readonly Stopwatch _stopwatch = new Stopwatch();

        private GameState _state = GameState.Start;
        private int _score = 0;
        private int _highScore = 0;
        private float _energy = 100f;

        private int _currentZone = 0;
        private int _prevZone = 0;
        private float _transitionTimer = 0f;
        private BorderPylonEntity _borderPylon = null;
        private float _bannerTimer = 0f;
        private string _bannerText = "";

        private float _worldTime = 0f;
        private float _worldScroll = 0f;
        private float _pipeSpawnTimer = 0f;
        private float _droneSpawnTimer = 2.6f;
        private double _lastSeconds = 0.0;

        private float _shakeTime = 0f;
        private float _shakeIntensity = 0f;
        private float _flashAlpha = 0f;
        private Color _flashColor = Color.FromArgb(34, 255, 122);

        // Infinity Gauntlet Ulti Durumu
        private float _gauntletErrTimer = 0f; // Yetersiz puanda 2.5s kırmızı titreşim
        private float _gauntletSnapTimer = 0f; // Ekranda beliren şıklatma animasyonu
        private int _pendingDustColumns = 0;   // Henüz doğmamış sütunlar varsa 5'e tamamlar

        // Doctor Doom Oyuncu Durumu
        private float _doomX = 195f;
        private float _doomY = 265f;
        private float _doomVy = 0f;
        private float _doomTilt = 0f;
        private float _thrusterTimer = 0f;
        private float _castTimer = 0f;
        private readonly PointF[] _capeNodes = new PointF[5];

        // Varlık Listeleri
        private readonly List<PipeEntity> _pipes = new List<PipeEntity>();
        private readonly List<DroneEntity> _drones = new List<DroneEntity>();
        private readonly List<ProjectileEntity> _projectiles = new List<ProjectileEntity>();
        private readonly List<ParticleEntity> _particles = new List<ParticleEntity>();
        private readonly List<FloatingTextEntity> _floatingTexts = new List<FloatingTextEntity>();
        private readonly List<CloudEntity> _clouds = new List<CloudEntity>();
        private readonly List<EmberEntity> _embers = new List<EmberEntity>();

        // Etkileşimli HUD / Buton Dikdörtgenleri (900x600 mantıksal koordinatlar)
        private RectangleF _rectStartBtn = new RectangleF(275f, 388f, 350f, 52f);
        private RectangleF _rectRestartBtn = new RectangleF(275f, 404f, 350f, 52f);
        private RectangleF _rectWinRestartBtn = new RectangleF(275f, 368f, 350f, 52f);
        private RectangleF _rectFireBtn = new RectangleF(654f, 552f, 230f, 36f);
        private RectangleF _rectMuteBtn = new RectangleF(762f, 14f, 54f, 42f);
        private RectangleF _rectGauntletCircle = new RectangleF(824f, 12f, 60f, 60f);

        private readonly string _saveFilePath;

        public GameForm()
        {
            Text = "FLAPPY DOOM | Battleworld Fethi";
            ClientSize = new Size(900, 600);
            MinimumSize = new Size(600, 400);
            BackColor = Color.FromArgb(7, 10, 8);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            UpdateStyles();

            _saveFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "flappy_doom_best.dat");
            LoadHighScore();

            _domains = CreateDomains();
            InitAmbientElements();
            ResetCapeNodes();

            _stopwatch.Start();
            _lastSeconds = _stopwatch.Elapsed.TotalSeconds;

            _frameTimer.Interval = 15; // ~60+ FPS akıcı döngü
            _frameTimer.Tick += OnFrameTick;
            _frameTimer.Start();
        }

        private void LoadHighScore()
        {
            try
            {
                if (File.Exists(_saveFilePath))
                {
                    string raw = File.ReadAllText(_saveFilePath).Trim();
                    int parsed;
                    if (int.TryParse(raw, out parsed) && parsed >= 0)
                        _highScore = parsed;
                }
            }
            catch
            {
            }
        }

        private void SaveHighScore()
        {
            try
            {
                File.WriteAllText(_saveFilePath, _highScore.ToString());
            }
            catch
            {
            }
        }

        private static Color HexColor(string hex)
        {
            return ColorTranslator.FromHtml(hex);
        }

        private static BattleworldDomain[] CreateDomains()
        {
            return new BattleworldDomain[]
            {
                new BattleworldDomain
                {
                    Id = 0,
                    Name = "BÖLGE I: KIYAMET ŞEHRİ",
                    ShortName = "KIYAMET ŞEHRİ",
                    Ruler = "İMPARATOR DOOM",
                    SkyStops = new Color[] { HexColor("#070308"), HexColor("#1a0b12"), HexColor("#0c1f1a"), HexColor("#122b23") },
                    CloudColor = Color.FromArgb(140, 22, 18, 28),
                    GroundTop = HexColor("#1e293b"),
                    GroundBot = HexColor("#020617"),
                    GroundTrim = HexColor("#22ff7a"),
                    BorderColor = HexColor("#39ff14")
                },
                new BattleworldDomain
                {
                    Id = 1,
                    Name = "BÖLGE II: MAESTRO KRALLIĞI",
                    ShortName = "MAESTRO KRALLIĞI",
                    Ruler = "MAESTRO HULK",
                    SkyStops = new Color[] { HexColor("#0b1105"), HexColor("#272409"), HexColor("#19350f"), HexColor("#1d3f12") },
                    CloudColor = Color.FromArgb(140, 34, 46, 16),
                    GroundTop = HexColor("#292514"),
                    GroundBot = HexColor("#090a04"),
                    GroundTrim = HexColor("#84cc16"),
                    BorderColor = HexColor("#a3e635")
                },
                new BattleworldDomain
                {
                    Id = 2,
                    Name = "BÖLGE III: TEKNOPOLİS",
                    ShortName = "TEKNOPOLİS",
                    Ruler = "SUPERIOR IRON MAN",
                    SkyStops = new Color[] { HexColor("#040917"), HexColor("#0c1f3d"), HexColor("#1c2942"), HexColor("#2b1912") },
                    CloudColor = Color.FromArgb(140, 15, 34, 62),
                    GroundTop = HexColor("#1e293b"),
                    GroundBot = HexColor("#060b16"),
                    GroundTrim = HexColor("#38bdf8"),
                    BorderColor = HexColor("#38bdf8")
                },
                new BattleworldDomain
                {
                    Id = 3,
                    Name = "BÖLGE IV: YIKIK ASGARD",
                    ShortName = "YIKIK ASGARD",
                    Ruler = "THOR KOLORDUSU",
                    SkyStops = new Color[] { HexColor("#0d051c"), HexColor("#261247"), HexColor("#3d2214"), HexColor("#2e1a12") },
                    CloudColor = Color.FromArgb(132, 44, 24, 78),
                    GroundTop = HexColor("#332215"),
                    GroundBot = HexColor("#0c0704"),
                    GroundTrim = HexColor("#facc15"),
                    BorderColor = HexColor("#fde047")
                },
                new BattleworldDomain
                {
                    Id = 4,
                    Name = "BÖLGE V: HYDRA İMPARATORLUĞU",
                    ShortName = "HYDRA İMPARATORLUĞU",
                    Ruler = "ZOLA & STRUCKER",
                    SkyStops = new Color[] { HexColor("#120305"), HexColor("#36090f"), HexColor("#240a0e"), HexColor("#17090b") },
                    CloudColor = Color.FromArgb(140, 56, 12, 18),
                    GroundTop = HexColor("#27272a"),
                    GroundBot = HexColor("#09090b"),
                    GroundTrim = HexColor("#ef4444"),
                    BorderColor = HexColor("#f87171")
                },
                new BattleworldDomain
                {
                    Id = 5,
                    Name = "BÖLGE VI: K'UN-LUN VADİSİ",
                    ShortName = "K'UN-LUN VADİSİ",
                    Ruler = "ÖLÜMSÜZ IRON FIST",
                    SkyStops = new Color[] { HexColor("#051412"), HexColor("#0f332c"), HexColor("#1b4d3e"), HexColor("#2b4228") },
                    CloudColor = Color.FromArgb(132, 20, 62, 54),
                    GroundTop = HexColor("#1e3a34"),
                    GroundBot = HexColor("#061210"),
                    GroundTrim = HexColor("#fbbf24"),
                    BorderColor = HexColor("#fde68a")
                },
                new BattleworldDomain
                {
                    Id = 6,
                    Name = "BÖLGE VII: KLYNTAR KOVANI",
                    ShortName = "KLYNTAR KOVANI",
                    Ruler = "SİMBİYOT KRALI VENOM",
                    SkyStops = new Color[] { HexColor("#05020a"), HexColor("#160726"), HexColor("#210b36"), HexColor("#12061c") },
                    CloudColor = Color.FromArgb(148, 30, 10, 48),
                    GroundTop = HexColor("#1e1b2e"),
                    GroundBot = HexColor("#06040a"),
                    GroundTrim = HexColor("#c084fc"),
                    BorderColor = HexColor("#d8b4fe")
                },
                new BattleworldDomain
                {
                    Id = 7,
                    Name = "BÖLGE VIII: X-TOPRAKLARI",
                    ShortName = "X-TOPRAKLARI",
                    Ruler = "MAGNETO & PROFESÖR X",
                    SkyStops = new Color[] { HexColor("#090514"), HexColor("#221038"), HexColor("#38142c"), HexColor("#1b1429") },
                    CloudColor = Color.FromArgb(138, 42, 18, 56),
                    GroundTop = HexColor("#272338"),
                    GroundBot = HexColor("#090712"),
                    GroundTrim = HexColor("#f472b6"),
                    BorderColor = HexColor("#f9a8d4")
                },
                new BattleworldDomain
                {
                    Id = 8,
                    Name = "BÖLGE IX: YENİ XANDAR",
                    ShortName = "YENİ XANDAR",
                    Ruler = "NOVA PRIME",
                    SkyStops = new Color[] { HexColor("#03081a"), HexColor("#0a1f4d"), HexColor("#14366e"), HexColor("#1e2e4a") },
                    CloudColor = Color.FromArgb(132, 16, 44, 92),
                    GroundTop = HexColor("#1e3a5f"),
                    GroundBot = HexColor("#061024"),
                    GroundTrim = HexColor("#facc15"),
                    BorderColor = HexColor("#fef08a")
                },
                new BattleworldDomain
                {
                    Id = 9,
                    Name = "BÖLGE X: DOOMSTADT KALESİ",
                    ShortName = "DOOMSTADT KALESİ",
                    Ruler = "TANRI İMPARATOR DOOM",
                    SkyStops = new Color[] { HexColor("#030d07"), HexColor("#092917"), HexColor("#114226"), HexColor("#184d2e") },
                    CloudColor = Color.FromArgb(140, 12, 54, 30),
                    GroundTop = HexColor("#143322"),
                    GroundBot = HexColor("#040f09"),
                    GroundTrim = HexColor("#22ff7a"),
                    BorderColor = HexColor("#86efac")
                }
            };
        }

        private void InitAmbientElements()
        {
            _clouds.Clear();
            for (int i = 0; i < 7; i++)
            {
                _clouds.Add(new CloudEntity
                {
                    X = (i * 155f) % LOGICAL_WIDTH,
                    Y = 45f + (i % 4) * 52f,
                    W = 110f + (i % 3) * 42f,
                    H = 26f + (i % 2) * 10f,
                    Speed = 14f + (i % 3) * 6f
                });
            }

            _embers.Clear();
            for (int i = 0; i < 26; i++)
            {
                _embers.Add(new EmberEntity
                {
                    X = (float)(_rng.NextDouble() * LOGICAL_WIDTH),
                    Y = (float)(_rng.NextDouble() * (LOGICAL_HEIGHT - GROUND_HEIGHT)),
                    Size = 1.5f + (float)(_rng.NextDouble() * 2.2),
                    Vx = -18f - (float)(_rng.NextDouble() * 25.0),
                    Vy = -12f - (float)(_rng.NextDouble() * 22.0),
                    Phase = (float)(_rng.NextDouble() * Math.PI * 2.0)
                });
            }
        }

        private void ResetCapeNodes()
        {
            for (int i = 0; i < _capeNodes.Length; i++)
            {
                _capeNodes[i] = new PointF(-12f - i * 13.5f, -4f + i * 2.5f);
            }
        }

        private void StartGame()
        {
            _score = 0;
            _energy = 100f;
            _currentZone = 0;
            _prevZone = 0;
            _transitionTimer = 0f;
            _borderPylon = null;
            _bannerTimer = 0f;
            _bannerText = "";

            _worldScroll = 0f;
            _pipeSpawnTimer = 0.35f;
            _droneSpawnTimer = 2.4f;
            _shakeTime = 0f;
            _flashAlpha = 0f;
            _gauntletErrTimer = 0f;
            _gauntletSnapTimer = 0f;
            _pendingDustColumns = 0;

            _doomX = 195f;
            _doomY = 265f;
            _doomVy = 0f;
            _doomTilt = 0f;
            _thrusterTimer = 0f;
            _castTimer = 0f;
            ResetCapeNodes();

            _pipes.Clear();
            _drones.Clear();
            _projectiles.Clear();
            _particles.Clear();
            _floatingTexts.Clear();

            _state = GameState.Playing;
        }

        private void Jump()
        {
            if (_state != GameState.Playing) return;
            _doomVy = JUMP_IMPULSE;
            _thrusterTimer = 0.22f;
            _sound.Play("jump");
            SpawnExplosion(_doomX - 6f, _doomY + 26f, new Color[] { HexColor("#22ff7a"), HexColor("#bbf7d0"), HexColor("#38bdf8") }, 6, false);
        }

        private void FireArcaneBlast()
        {
            if (_state != GameState.Playing) return;
            if (_energy < BLAST_COST)
            {
                _sound.Play("empty");
                AddFloatingText(_doomX + 24f, _doomY - 24f, "YETERSİZ ENERJİ!", HexColor("#f87171"));
                return;
            }

            _energy = Math.Max(0f, _energy - BLAST_COST);
            _castTimer = 0.22f;
            _sound.Play("blast");

            float muzzleX = _doomX + 34f;
            float muzzleY = _doomY - 2f;

            _projectiles.Add(new ProjectileEntity
            {
                X = muzzleX,
                Y = muzzleY,
                Vx = 680f,
                Radius = 10f
            });

            SpawnExplosion(muzzleX, muzzleY, new Color[] { HexColor("#ecfdf5"), HexColor("#22ff7a"), HexColor("#4ade80") }, 8, false);
        }

        // --- INFINITY GAUNTLET ULTİ (G TUŞU — 20 PUAN KARŞILIĞI 5 SÜTUNU TOZA ÇEVİRİR) ---
        private void ActivateInfinityGauntlet()
        {
            if (_state != GameState.Playing) return;

            if (_score < GAUNTLET_COST)
            {
                // Yetersiz puan: Sağ üst köşedeki daire 2.5 saniye boyunca kırmızı yanarak titrer
                _gauntletErrTimer = 2.5f;
                _sound.Play("gauntlet_err");
                AddFloatingText(820f, 92f, "YETERSİZ PUAN (20 GEREKLİ)", HexColor("#ef4444"));
                return;
            }

            // 20 puan düşülür
            _score = Math.Max(0, _score - GAUNTLET_COST);
            int syncedZone = Math.Min(_domains.Length - 1, _score / 10);
            if (syncedZone != _currentZone)
            {
                _prevZone = _currentZone;
                _currentZone = syncedZone;
                _transitionTimer = TRANSITION_DURATION;
            }

            _gauntletErrTimer = 0f;
            _gauntletSnapTimer = 1.45f;
            _sound.Play("snap");
            TriggerShake(8.5f, 0.32f);
            TriggerFlash(HexColor("#facc15"), 0.42f);

            AddFloatingText(_doomX + 40f, _doomY - 42f, "-20 PUAN | SONSUZLUK ŞIKLATMASI!", HexColor("#facc15"));

            // Önümüzdeki 5 sütunu puansız şekilde toza çevir
            int remainingToDust = GAUNTLET_DUST_COUNT;
            for (int i = 0; i < _pipes.Count && remainingToDust > 0; i++)
            {
                PipeEntity p = _pipes[i];
                if (!p.Dusted && !p.Passed && (p.X + p.Width >= _doomX - 10f))
                {
                    DustPipe(p);
                    remainingToDust--;
                }
            }

            // Ekranda 5'ten az sütun varsa, yeni doğacak sütunların da kalan hak kadar toza dönüşmesini sağla
            _pendingDustColumns += remainingToDust;
        }

        private void DustPipe(PipeEntity p)
        {
            p.Dusted = true;
            p.Passed = true; // Silinen kolonlardan geçilse bile kesinlikle puan alınamaz
            p.BarrierAlive = false;

            float groundY = LOGICAL_HEIGHT - GROUND_HEIGHT;
            float topBottom = p.GapY - p.GapHeight * 0.5f;
            float bottomTop = p.GapY + p.GapHeight * 0.5f;

            Color[] dustColors = new Color[]
            {
                HexColor("#d6d3d1"),
                HexColor("#a8a29e"),
                HexColor("#78716c"),
                HexColor("#fde047"),
                HexColor("#57534e")
            };

            // Üst sütun kül parçacıkları
            for (int y = 14; y < topBottom; y += 22)
            {
                SpawnAshParticles(p.X + p.Width * 0.5f, y, dustColors, 4);
            }
            // Alt sütun kül parçacıkları
            for (int y = (int)bottomTop + 14; y < groundY; y += 22)
            {
                SpawnAshParticles(p.X + p.Width * 0.5f, y, dustColors, 4);
            }

            AddFloatingText(p.X + p.Width * 0.5f, p.GapY, "TOZA DÖNÜŞTÜ (0 PUAN)", HexColor("#fde047"));
        }

        private void SpawnAshParticles(float cx, float cy, Color[] colors, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float px = cx + (float)(_rng.NextDouble() - 0.5) * PIPE_WIDTH;
                float py = cy + (float)(_rng.NextDouble() - 0.5) * 18f;
                _particles.Add(new ParticleEntity
                {
                    X = px,
                    Y = py,
                    Vx = -35f - (float)(_rng.NextDouble() * 85.0),
                    Vy = -20f - (float)(_rng.NextDouble() * 55.0),
                    GravityScale = -0.15f, // Hafifçe rüzgârda savrulan kül
                    Size = 2.4f + (float)(_rng.NextDouble() * 3.8),
                    Color = colors[_rng.Next(colors.Length)],
                    Life = 0.65f + (float)(_rng.NextDouble() * 0.55),
                    MaxLife = 1.2f,
                    Shard = true,
                    Rot = (float)(_rng.NextDouble() * Math.PI * 2.0),
                    Vrot = (float)((_rng.NextDouble() - 0.5) * 8.0)
                });
            }
        }

        private void AddScore(int points)
        {
            if (_state != GameState.Playing) return;
            _score = Math.Min(WIN_SCORE, _score + points);

            if (_score > _highScore)
            {
                _highScore = _score;
                SaveHighScore();
            }

            if (_score >= WIN_SCORE)
            {
                _sound.Play("win");
                TriggerFlash(HexColor("#22ff7a"), 0.35f);
                _state = GameState.Win;
                return;
            }

            int targetZone = Math.Min(_domains.Length - 1, _score / 10);
            if (targetZone != _currentZone)
            {
                _prevZone = _currentZone;
                _currentZone = targetZone;
                _transitionTimer = TRANSITION_DURATION;
                _borderPylon = new BorderPylonEntity
                {
                    X = LOGICAL_WIDTH + 40f,
                    ZoneIndex = _currentZone
                };
                BattleworldDomain dom = _domains[_currentZone];
                _bannerText = "BATTLEWORLD SINIRI AŞILDI — " + dom.Name;
                _bannerTimer = 3.2f;
                _sound.Play("zone");
                TriggerFlash(dom.BorderColor, 0.22f);
            }
        }

        private void TriggerGameOver()
        {
            if (_state != GameState.Playing) return;
            _sound.Play("crash");
            TriggerShake(9f, 0.35f);
            TriggerFlash(HexColor("#ef4444"), 0.38f);
            SpawnExplosion(_doomX, _doomY, new Color[] { HexColor("#22ff7a"), HexColor("#ef4444"), HexColor("#facc15"), HexColor("#cbd5e1") }, 28, true);
            _state = GameState.GameOver;
        }

        private void TriggerShake(float intensity, float duration)
        {
            _shakeIntensity = intensity;
            _shakeTime = duration;
        }

        private void TriggerFlash(Color color, float alpha)
        {
            _flashColor = color;
            _flashAlpha = alpha;
        }

        private void AddFloatingText(float x, float y, string text, Color color)
        {
            _floatingTexts.Add(new FloatingTextEntity
            {
                X = x,
                Y = y,
                Text = text,
                Color = color,
                Vy = -44f,
                Life = 0.95f,
                MaxLife = 0.95f
            });
        }

        private void SpawnExplosion(float x, float y, Color[] colors, int count, bool shardMode)
        {
            for (int i = 0; i < count; i++)
            {
                double ang = _rng.NextDouble() * Math.PI * 2.0;
                double spd = 45.0 + _rng.NextDouble() * 190.0;
                _particles.Add(new ParticleEntity
                {
                    X = x,
                    Y = y,
                    Vx = (float)(Math.Cos(ang) * spd),
                    Vy = (float)(Math.Sin(ang) * spd),
                    GravityScale = 1.0f,
                    Size = 2.5f + (float)(_rng.NextDouble() * 4.5),
                    Color = colors[i % colors.Length],
                    Life = 0.35f + (float)(_rng.NextDouble() * 0.35),
                    MaxLife = 0.7f,
                    Shard = shardMode,
                    Rot = (float)(_rng.NextDouble() * Math.PI * 2.0),
                    Vrot = (float)((_rng.NextDouble() - 0.5) * 10.0)
                });
            }
        }

        private void SpawnPipe()
        {
            float groundY = LOGICAL_HEIGHT - GROUND_HEIGHT;
            float margin = 95f;
            float minGapY = margin + PIPE_GAP * 0.5f;
            float maxGapY = groundY - margin - PIPE_GAP * 0.5f;
            float gapY = minGapY + (float)(_rng.NextDouble() * Math.Max(20f, maxGapY - minGapY));

            bool hasBarrier = (_score >= 2) && (_rng.NextDouble() < 0.52);
            bool oscillates = (_score >= 5) && (_rng.NextDouble() < Math.Min(0.65, 0.22 + _score * 0.005));

            PipeEntity pipe = new PipeEntity
            {
                X = LOGICAL_WIDTH + 40f,
                Width = PIPE_WIDTH,
                GapY = gapY,
                BaseGapY = gapY,
                GapHeight = PIPE_GAP,
                Passed = false,
                BarrierAlive = hasBarrier,
                Oscillates = oscillates,
                OscPhase = (float)(_rng.NextDouble() * Math.PI * 2.0),
                OscAmp = 26f + Math.Min(28f, _score * 0.3f),
                OscSpeed = 1.7f + Math.Min(1.1f, _score * 0.012f),
                Dusted = false
            };

            if (_pendingDustColumns > 0)
            {
                _pendingDustColumns--;
                pipe.X = LOGICAL_WIDTH - 30f;
                DustPipe(pipe);
            }

            _pipes.Add(pipe);
        }

        private void SpawnDrone()
        {
            float groundY = LOGICAL_HEIGHT - GROUND_HEIGHT;
            float dy = 85f + (float)(_rng.NextDouble() * (groundY - 170f));
            _drones.Add(new DroneEntity
            {
                X = LOGICAL_WIDTH + 36f,
                Y = dy,
                BaseY = dy,
                Radius = 16f,
                Speed = 315f + Math.Min(120f, _score * 1.4f),
                Phase = (float)(_rng.NextDouble() * Math.PI * 2.0)
            });
        }

        private static bool CircleRectOverlap(float cx, float cy, float cr, float rx, float ry, float rw, float rh)
        {
            float closestX = Math.Max(rx, Math.Min(cx, rx + rw));
            float closestY = Math.Max(ry, Math.Min(cy, ry + rh));
            float dx = cx - closestX;
            float dy = cy - closestY;
            return (dx * dx + dy * dy) < (cr * cr);
        }

        // --- ANA DÖNGÜ VE GÜNCELLEME ---
        private void OnFrameTick(object sender, EventArgs e)
        {
            double now = _stopwatch.Elapsed.TotalSeconds;
            float dt = (float)(now - _lastSeconds);
            _lastSeconds = now;
            if (dt < 0.001f) dt = 0.001f;
            if (dt > 0.05f) dt = 0.05f;

            UpdateGame(dt);
            Invalidate();
        }

        private void UpdateGame(float dt)
        {
            _worldTime += dt;

            for (int i = 0; i < _clouds.Count; i++)
            {
                CloudEntity c = _clouds[i];
                c.X -= c.Speed * dt;
                if (c.X + c.W < -20f)
                    c.X = LOGICAL_WIDTH + 30f;
            }

            for (int i = 0; i < _embers.Count; i++)
            {
                EmberEntity em = _embers[i];
                em.Phase += dt * 3f;
                em.X += em.Vx * dt;
                em.Y += em.Vy * dt;
                if (em.X < -10f) em.X = LOGICAL_WIDTH + 10f;
                if (em.Y < -10f) em.Y = LOGICAL_HEIGHT - GROUND_HEIGHT - 6f;
            }

            if (_shakeTime > 0f) _shakeTime = Math.Max(0f, _shakeTime - dt);
            if (_flashAlpha > 0f) _flashAlpha = Math.Max(0f, _flashAlpha - dt * 1.4f);
            if (_bannerTimer > 0f) _bannerTimer = Math.Max(0f, _bannerTimer - dt);
            if (_gauntletErrTimer > 0f) _gauntletErrTimer = Math.Max(0f, _gauntletErrTimer - dt);
            if (_gauntletSnapTimer > 0f) _gauntletSnapTimer = Math.Max(0f, _gauntletSnapTimer - dt);

            if (_state == GameState.Start)
            {
                _worldScroll += 95f * dt;
                _doomY = 265f + (float)(Math.Sin(_worldTime * 3.2) * 14.0);
                _doomTilt = (float)(Math.Cos(_worldTime * 3.2) * 0.08);
                UpdateCapeNodes(dt, 0f);
                return;
            }

            if (_state != GameState.Playing)
            {
                UpdateParticlesAndTexts(dt);
                return;
            }

            float currentSpeed = BASE_SCROLL_SPEED + Math.Min(115f, _score * 1.15f);
            _worldScroll += currentSpeed * dt;

            if (_transitionTimer > 0f)
                _transitionTimer = Math.Max(0f, _transitionTimer - dt);

            if (_borderPylon != null)
            {
                _borderPylon.X -= ((LOGICAL_WIDTH + 140f) / TRANSITION_DURATION) * dt;
                if (_borderPylon.X < -140f)
                    _borderPylon = null;
            }

            if (_energy < 100f)
                _energy = Math.Min(100f, _energy + ENERGY_REGEN * dt);

            // Doctor Doom Dikey Fiziği (0.8x Kalibre)
            _doomVy = Math.Min(MAX_FALL_SPEED, _doomVy + GRAVITY * dt);
            _doomY += _doomVy * dt;

            float targetTilt = Math.Max(-0.42f, Math.Min(0.62f, _doomVy / 650f));
            _doomTilt += (targetTilt - _doomTilt) * Math.Min(1f, dt * 12f);

            if (_thrusterTimer > 0f) _thrusterTimer = Math.Max(0f, _thrusterTimer - dt);
            if (_castTimer > 0f) _castTimer = Math.Max(0f, _castTimer - dt);

            UpdateCapeNodes(dt, _doomVy);

            float groundY = LOGICAL_HEIGHT - GROUND_HEIGHT;
            if (_doomY - PLAYER_RADIUS < 6f)
            {
                _doomY = 6f + PLAYER_RADIUS;
                if (_doomVy < 0f) _doomVy = 0f;
            }
            if (_doomY + PLAYER_RADIUS >= groundY)
            {
                _doomY = groundY - PLAYER_RADIUS;
                TriggerGameOver();
                return;
            }

            _pipeSpawnTimer -= dt;
            if (_pipeSpawnTimer <= 0f)
            {
                SpawnPipe();
                _pipeSpawnTimer = Math.Max(1.42f, PIPE_SPAWN_INTERVAL - _score * 0.0045f);
            }

            _droneSpawnTimer -= dt;
            if (_droneSpawnTimer <= 0f)
            {
                if (_score >= 1)
                    SpawnDrone();
                _droneSpawnTimer = Math.Max(1.8f, 3.3f - _score * 0.012f);
            }

            // Kuleler ve Fantastik Kalkanlar
            for (int i = _pipes.Count - 1; i >= 0; i--)
            {
                PipeEntity p = _pipes[i];
                p.X -= currentSpeed * dt;

                if (p.Dusted)
                {
                    if (p.X + p.Width < -50f)
                        _pipes.RemoveAt(i);
                    continue;
                }

                if (p.Oscillates)
                {
                    p.OscPhase += p.OscSpeed * dt;
                    float minCenter = 95f + p.GapHeight * 0.5f;
                    float maxCenter = groundY - 95f - p.GapHeight * 0.5f;
                    float rawY = p.BaseGapY + (float)(Math.Sin(p.OscPhase) * p.OscAmp);
                    p.GapY = Math.Max(minCenter, Math.Min(maxCenter, rawY));
                }

                float topBottom = p.GapY - p.GapHeight * 0.5f;
                float bottomTop = p.GapY + p.GapHeight * 0.5f;

                if (topBottom > 0f && CircleRectOverlap(_doomX, _doomY, PLAYER_RADIUS, p.X, 0f, p.Width, topBottom))
                {
                    TriggerGameOver();
                    return;
                }

                if (bottomTop < groundY && CircleRectOverlap(_doomX, _doomY, PLAYER_RADIUS, p.X, bottomTop, p.Width, groundY - bottomTop))
                {
                    TriggerGameOver();
                    return;
                }

                if (p.BarrierAlive)
                {
                    float bx = p.X + p.Width * 0.5f - 8f;
                    if (CircleRectOverlap(_doomX, _doomY, PLAYER_RADIUS, bx, topBottom, 16f, p.GapHeight))
                    {
                        TriggerGameOver();
                        return;
                    }
                }

                if (!p.Passed && (p.X + p.Width < _doomX))
                {
                    p.Passed = true;
                    _sound.Play("score");
                    AddFloatingText(_doomX, _doomY - 28f, "+1", HexColor("#22ff7a"));
                    AddScore(1);
                    if (_state != GameState.Playing) return;
                }

                if (p.X + p.Width < -50f)
                    _pipes.RemoveAt(i);
            }

            // Devriye Dronları
            for (int i = _drones.Count - 1; i >= 0; i--)
            {
                DroneEntity d = _drones[i];
                d.X -= d.Speed * dt;
                d.Phase += dt * 4.5f;
                d.Y = d.BaseY + (float)(Math.Sin(d.Phase) * 24.0);

                float dx = _doomX - d.X;
                float dy = _doomY - d.Y;
                float hitDist = PLAYER_RADIUS + d.Radius - 2f;
                if (dx * dx + dy * dy < hitDist * hitDist)
                {
                    TriggerGameOver();
                    return;
                }

                if (d.X + d.Radius < -40f)
                    _drones.RemoveAt(i);
            }

            // Arkan Enerji Mermileri
            for (int i = _projectiles.Count - 1; i >= 0; i--)
            {
                ProjectileEntity proj = _projectiles[i];
                proj.Trail.Add(new PointF(proj.X, proj.Y));
                if (proj.Trail.Count > 7)
                    proj.Trail.RemoveAt(0);

                proj.X += proj.Vx * dt;
                bool consumed = false;

                for (int j = 0; j < _pipes.Count; j++)
                {
                    PipeEntity p = _pipes[j];
                    if (p.Dusted || !p.BarrierAlive) continue;
                    float bx = p.X + p.Width * 0.5f - 8f;
                    float topBottom = p.GapY - p.GapHeight * 0.5f;
                    if (CircleRectOverlap(proj.X, proj.Y, proj.Radius, bx - 4f, topBottom, 24f, p.GapHeight))
                    {
                        p.BarrierAlive = false;
                        consumed = true;
                        _energy = Math.Min(100f, _energy + ENERGY_REFUND);
                        _sound.Play("shatter");
                        TriggerShake(4.5f, 0.16f);
                        SpawnExplosion(bx + 8f, proj.Y, new Color[] { HexColor("#38bdf8"), HexColor("#e0f2fe"), HexColor("#22ff7a") }, 18, true);
                        AddFloatingText(bx + 8f, proj.Y - 16f, "+1 KALKAN | +%25 ENERJİ", HexColor("#38bdf8"));
                        AddScore(1);
                        if (_state != GameState.Playing) return;
                        break;
                    }
                }

                if (!consumed)
                {
                    for (int k = _drones.Count - 1; k >= 0; k--)
                    {
                        DroneEntity d = _drones[k];
                        float dx = proj.X - d.X;
                        float dy = proj.Y - d.Y;
                        float hitR = proj.Radius + d.Radius + 4f;
                        if (dx * dx + dy * dy <= hitR * hitR)
                        {
                            _drones.RemoveAt(k);
                            consumed = true;
                            _energy = Math.Min(100f, _energy + ENERGY_REFUND);
                            _sound.Play("shatter");
                            TriggerShake(5.5f, 0.18f);
                            SpawnExplosion(d.X, d.Y, new Color[] { HexColor("#ef4444"), HexColor("#facc15"), HexColor("#22ff7a") }, 20, true);
                            AddFloatingText(d.X, d.Y - 18f, "+2 DRON | +%25 ENERJİ", HexColor("#facc15"));
                            AddScore(2);
                            if (_state != GameState.Playing) return;
                            break;
                        }
                    }
                }

                if (consumed || proj.X > LOGICAL_WIDTH + 40f)
                    _projectiles.RemoveAt(i);
            }

            UpdateParticlesAndTexts(dt);
        }

        private void UpdateCapeNodes(float dt, float vy)
        {
            _capeNodes[0] = new PointF(-12f, -4f);
            for (int i = 1; i < _capeNodes.Length; i++)
            {
                PointF prev = _capeNodes[i - 1];
                PointF curr = _capeNodes[i];
                float targetX = prev.X - 13.5f;
                float flutter = (float)(Math.Sin(_worldTime * 15.0 - i * 1.1) * (2.6 + i * 0.7));
                float dragY = (-vy * 0.016f) * i;
                float targetY = prev.Y + 1.8f + flutter + dragY;
                float nx = curr.X + (targetX - curr.X) * Math.Min(1f, dt * 22f);
                float ny = curr.Y + (targetY - curr.Y) * Math.Min(1f, dt * 16f);
                _capeNodes[i] = new PointF(nx, ny);
            }
        }

        private void UpdateParticlesAndTexts(float dt)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                ParticleEntity p = _particles[i];
                p.Life -= dt;
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
                p.Vy += 260f * p.GravityScale * dt;
                p.Rot += p.Vrot * dt;
                if (p.Life <= 0f)
                    _particles.RemoveAt(i);
            }

            for (int i = _floatingTexts.Count - 1; i >= 0; i--)
            {
                FloatingTextEntity pop = _floatingTexts[i];
                pop.Life -= dt;
                pop.Y += pop.Vy * dt;
                if (pop.Life <= 0f)
                    _floatingTexts.RemoveAt(i);
            }
        }

        // --- GDI+ ÇİZİM YARDIMCILARI ---
        private static GraphicsPath CreateRoundRectPath(float x, float y, float w, float h, float r)
        {
            GraphicsPath path = new GraphicsPath();
            float radius = Math.Max(0f, Math.Min(r, Math.Min(w * 0.5f, h * 0.5f)));
            if (radius <= 0.1f)
            {
                path.AddRectangle(new RectangleF(x, y, Math.Max(0.1f, w), Math.Max(0.1f, h)));
                return path;
            }
            float d = radius * 2f;
            path.AddArc(x, y, d, d, 180f, 90f);
            path.AddArc(x + w - d, y, d, d, 270f, 90f);
            path.AddArc(x + w - d, y + h - d, d, d, 0f, 90f);
            path.AddArc(x, y + h - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        private static void FillRoundRect(Graphics g, Brush brush, float x, float y, float w, float h, float r)
        {
            using (GraphicsPath path = CreateRoundRectPath(x, y, w, h, r))
            {
                g.FillPath(brush, path);
            }
        }

        private static void DrawRoundRect(Graphics g, Pen pen, float x, float y, float w, float h, float r)
        {
            using (GraphicsPath path = CreateRoundRectPath(x, y, w, h, r))
            {
                g.DrawPath(pen, path);
            }
        }

        private static void FillRadialCircle(Graphics g, float cx, float cy, float radius, Color centerColor, Color edgeColor)
        {
            float r = Math.Max(1f, radius);
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(cx - r, cy - r, r * 2f, r * 2f);
                using (PathGradientBrush pgb = new PathGradientBrush(path))
                {
                    pgb.CenterColor = centerColor;
                    pgb.SurroundColors = new Color[] { edgeColor };
                    g.FillPath(pgb, path);
                }
            }
        }

        private static Color LerpColor(Color a, Color b, float t)
        {
            float c = Math.Max(0f, Math.Min(1f, t));
            int r = (int)Math.Round(a.R + (b.R - a.R) * c);
            int gr = (int)Math.Round(a.G + (b.G - a.G) * c);
            int bl = (int)Math.Round(a.B + (b.B - a.B) * c);
            return Color.FromArgb(255, r, gr, bl);
        }

        // --- ANA ÇİZİM (ONPAINT) ---
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            g.Clear(Color.FromArgb(7, 10, 8));

            // 900x600 Mantıksal Çözünürlüğü Pencereye Orantılı Ölçekle
            float scaleX = ClientSize.Width / LOGICAL_WIDTH;
            float scaleY = ClientSize.Height / LOGICAL_HEIGHT;
            float scale = Math.Min(scaleX, scaleY);
            if (scale <= 0.01f) scale = 1f;

            float offsetX = (ClientSize.Width - LOGICAL_WIDTH * scale) * 0.5f;
            float offsetY = (ClientSize.Height - LOGICAL_HEIGHT * scale) * 0.5f;

            GraphicsState rootState = g.Save();
            g.TranslateTransform(offsetX, offsetY);
            g.ScaleTransform(scale, scale);
            g.SetClip(new RectangleF(0f, 0f, LOGICAL_WIDTH, LOGICAL_HEIGHT));

            if (_shakeTime > 0f && _shakeIntensity > 0f)
            {
                float sx = (float)((_rng.NextDouble() - 0.5) * 2.0 * _shakeIntensity);
                float sy = (float)((_rng.NextDouble() - 0.5) * 2.0 * _shakeIntensity);
                g.TranslateTransform(sx, sy);
            }

            DrawBackground(g);
            DrawPipes(g);
            DrawDrones(g);
            DrawProjectiles(g);
            DrawDoctorDoom(g);
            DrawGroundAndBorder(g);
            DrawParticlesAndTexts(g);

            // Ekranda Şıklatılan Dev Infinity Gauntlet Animasyonu
            if (_gauntletSnapTimer > 0f)
            {
                DrawGiantSnappingGauntlet(g);
            }

            // Oyun İçi HUD + Sağ Üst Infinity Gauntlet Dairesi
            DrawHUD(g);

            // Başlangıç / Oyun Bitti / 100 Puan Kazandın Ekranları
            if (_state == GameState.Start)
                DrawStartOverlay(g);
            else if (_state == GameState.GameOver)
                DrawGameOverOverlay(g);
            else if (_state == GameState.Win)
                DrawWinOverlay(g);

            if (_flashAlpha > 0f)
            {
                int a = Math.Max(0, Math.Min(255, (int)(_flashAlpha * 255f)));
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(a, _flashColor)))
                {
                    g.FillRectangle(fb, 0f, 0f, LOGICAL_WIDTH, LOGICAL_HEIGHT);
                }
            }

            g.Restore(rootState);
        }

        // --- SAĞ ÜSTTE İKİYE BÖLÜNMÜŞ KOZMİK AY (x=740, y=105) ---
        private void DrawShatteredMoon(Graphics g)
        {
            float mx = 740f;
            float my = 105f;
            float r = 56f;
            float pulse = 0.8f + (float)(Math.Sin(_worldTime * 4.5) * 0.2);

            GraphicsState st = g.Save();
            g.TranslateTransform(mx, my);

            FillRadialCircle(g, 0f, 0f, r * 2.1f,
                Color.FromArgb((int)(72 * pulse), 250, 204, 21),
                Color.FromArgb(0, 0, 0, 0));

            g.RotateTransform(-27.5f);

            // Yarık Hattındaki Plazma Enerjisi
            using (LinearGradientBrush fg = new LinearGradientBrush(
                new PointF(0f, -18f), new PointF(0f, 18f),
                Color.FromArgb((int)(220 * pulse), 250, 204, 21),
                Color.FromArgb((int)(220 * pulse), 239, 68, 68)))
            {
                g.FillRectangle(fg, -r - 12f, -14f, (r + 12f) * 2f, 28f);
            }

            float sep = 8f + (float)(Math.Sin(_worldTime * 2.4) * 1.8);

            // Üst Yarım Küre
            GraphicsState topSt = g.Save();
            g.TranslateTransform(0f, -sep);
            using (GraphicsPath topPath = new GraphicsPath())
            {
                topPath.AddArc(-r, -r, r * 2f, r * 2f, 180f, 180f);
                topPath.AddLine(r * 0.65f, 4f, r * 0.25f, -3f);
                topPath.AddLine(r * 0.25f, -3f, -r * 0.2f, 5f);
                topPath.AddLine(-r * 0.2f, 5f, -r * 0.65f, -2f);
                topPath.CloseFigure();

                using (SolidBrush tb = new SolidBrush(HexColor("#cbd5e1")))
                    g.FillPath(tb, topPath);
                using (Pen tp = new Pen(HexColor("#fde047"), 2f))
                    g.DrawPath(tp, topPath);
            }
            using (SolidBrush crater = new SolidBrush(Color.FromArgb(90, 71, 85, 105)))
            {
                g.FillEllipse(crater, -29f, -33f, 18f, 18f);
                g.FillEllipse(crater, 9.5f, -24.5f, 13f, 13f);
            }
            g.Restore(topSt);

            // Alt Yarım Küre
            GraphicsState botSt = g.Save();
            g.TranslateTransform(2f, sep);
            using (GraphicsPath botPath = new GraphicsPath())
            {
                botPath.AddArc(-r, -r, r * 2f, r * 2f, 0f, 180f);
                botPath.AddLine(-r * 0.65f, -2f, -r * 0.2f, 5f);
                botPath.AddLine(-r * 0.2f, 5f, r * 0.25f, -3f);
                botPath.AddLine(r * 0.25f, -3f, r * 0.65f, 4f);
                botPath.CloseFigure();

                using (SolidBrush bb = new SolidBrush(HexColor("#94a3b8")))
                    g.FillPath(bb, botPath);
                using (Pen bp = new Pen(HexColor("#22ff7a"), 2f))
                    g.DrawPath(bp, botPath);
            }
            using (SolidBrush crater = new SolidBrush(Color.FromArgb(96, 51, 65, 85)))
            {
                g.FillEllipse(crater, 5.5f, 13.5f, 17f, 17f);
                g.FillEllipse(crater, -23.5f, 10.5f, 11f, 11f);
            }
            g.Restore(botSt);

            // Çatlak Hattında Süzülen Kaya Parçaları
            for (int d = 0; d < 12; d++)
            {
                float dx = -r * 0.85f + d * ((r * 1.7f) / 11f);
                float dy = (float)(Math.Sin(_worldTime * 3.5 + d * 1.7) * 5.0);
                float sz = 2.2f + (d % 3) * 1.4f;
                using (SolidBrush sb = new SolidBrush(d % 2 == 0 ? HexColor("#fde047") : HexColor("#94a3b8")))
                    g.FillRectangle(sb, dx - sz * 0.5f, dy - sz * 0.5f, sz, sz);
            }

            g.Restore(st);
        }

        // --- 10 BATTLEWORLD KRALLIĞININ GÖKYÜZÜNDEKİ BARONLARI ---
        private void DrawDomainRuler(Graphics g, int domainIdx)
        {
            Color ink = HexColor("#070b08");
            float rx = 505f;
            float ry = 228f + (float)(Math.Sin(_worldTime * 2.1) * 7.0);
            float pulse = 0.78f + (float)(Math.Sin(_worldTime * 5.2) * 0.22);

            GraphicsState st = g.Save();
            g.TranslateTransform(rx, ry);

            if (domainIdx == 0)
            {
                // BÖLGE I: İMPARATOR DOOM (Zümrüt Hologram)
                FillRadialCircle(g, 0f, -8f, 130f, Color.FromArgb((int)(88 * pulse), 34, 255, 122), Color.FromArgb(0, 0, 0, 0));
                using (GraphicsPath cloak = new GraphicsPath())
                {
                    cloak.AddLine(-46f, 62f, -32f, -32f);
                    cloak.AddLine(-32f, -32f, 0f, -54f);
                    cloak.AddLine(0f, -54f, 32f, -32f);
                    cloak.AddLine(32f, -32f, 46f, 62f);
                    cloak.CloseFigure();
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(195, 6, 78, 59)))
                        g.FillPath(b, cloak);
                    using (Pen p = new Pen(HexColor("#22ff7a"), 2.2f))
                        g.DrawPath(p, cloak);
                }

                PointF[] mask = new PointF[]
                {
                    new PointF(-13f, -36f), new PointF(13f, -36f), new PointF(15f, -16f),
                    new PointF(9f, -4f), new PointF(-9f, -4f), new PointF(-15f, -16f)
                };
                using (SolidBrush mb = new SolidBrush(Color.FromArgb(200, 16, 185, 129)))
                    g.FillPolygon(mb, mask);
                using (Pen mp = new Pen(HexColor("#22ff7a"), 2f))
                    g.DrawPolygon(mp, mask);

                using (SolidBrush eyes = new SolidBrush(HexColor("#ecfdf5")))
                {
                    g.FillRectangle(eyes, -9f, -24f, 6f, 3.5f);
                    g.FillRectangle(eyes, 3f, -24f, 6f, 3.5f);
                }

                using (Pen scan = new Pen(Color.FromArgb(90, 167, 243, 208), 1.2f))
                {
                    for (int sy = -54; sy <= 60; sy += 7)
                        g.DrawLine(scan, -48f, sy, 48f, sy);
                }
            }
            else if (domainIdx == 1)
            {
                // BÖLGE II: MAESTRO HULK
                FillRadialCircle(g, 0f, 0f, 130f, Color.FromArgb((int)(92 * pulse), 163, 230, 53), Color.FromArgb(0, 0, 0, 0));
                using (SolidBrush throneB = new SolidBrush(HexColor("#3f3f46")))
                using (Pen inkP = new Pen(ink, 2.4f))
                {
                    FillRoundRect(g, throneB, -56f, -46f, 112f, 108f, 10f);
                    DrawRoundRect(g, inkP, -56f, -46f, 112f, 108f, 10f);

                    using (SolidBrush spikeB = new SolidBrush(HexColor("#71717a")))
                    {
                        for (int sp = -44; sp <= 44; sp += 22)
                        {
                            PointF[] tri = new PointF[] { new PointF(sp - 7f, -46f), new PointF(sp, -68f), new PointF(sp + 7f, -46f) };
                            g.FillPolygon(spikeB, tri);
                            g.DrawPolygon(inkP, tri);
                        }
                    }

                    using (SolidBrush bodyB = new SolidBrush(HexColor("#4d7c0f")))
                    {
                        FillRoundRect(g, bodyB, -44f, -18f, 88f, 66f, 16f);
                        DrawRoundRect(g, inkP, -44f, -18f, 88f, 66f, 16f);
                    }

                    using (SolidBrush headB = new SolidBrush(HexColor("#65a30d")))
                    {
                        g.FillEllipse(headB, -18f, -50f, 36f, 36f);
                        g.DrawEllipse(inkP, -18f, -50f, 36f, 36f);
                    }

                    PointF[] beard = new PointF[]
                    {
                        new PointF(-15f, -26f), new PointF(15f, -26f), new PointF(11f, -4f),
                        new PointF(0f, 2f), new PointF(-11f, -4f)
                    };
                    using (SolidBrush beardB = new SolidBrush(HexColor("#f8fafc")))
                        g.FillPolygon(beardB, beard);
                    g.DrawPolygon(inkP, beard);

                    using (SolidBrush eyes = new SolidBrush(HexColor("#bef264")))
                    {
                        g.FillRectangle(eyes, -10f, -35f, 7f, 4f);
                        g.FillRectangle(eyes, 3f, -35f, 7f, 4f);
                    }
                }
            }
            else if (domainIdx == 2)
            {
                // BÖLGE III: SUPERIOR IRON MAN (İlahi Beyaz Endo-Sym Zırh & Göksel Hale)
                Color edgeSlate = HexColor("#334155");
                FillRadialCircle(g, 0f, -14f, 145f, Color.FromArgb((int)(128 * pulse), 254, 249, 195), Color.FromArgb(0, 0, 0, 0));

                // Işık Huzmeleri
                GraphicsState raySt = g.Save();
                g.TranslateTransform(0f, -34f);
                g.RotateTransform(_worldTime * 14.3f);
                using (Pen rayP = new Pen(Color.FromArgb(88, 254, 249, 195), 1.6f))
                {
                    for (int ray = 0; ray < 12; ray++)
                    {
                        double rAng = (ray * Math.PI) / 6.0;
                        float innerRay = 36f;
                        float outerRay = (ray % 2 == 0) ? 74f : 58f;
                        g.DrawLine(rayP,
                            (float)(Math.Cos(rAng) * innerRay), (float)(Math.Sin(rAng) * innerRay),
                            (float)(Math.Cos(rAng) * outerRay), (float)(Math.Sin(rAng) * outerRay));
                    }
                }
                g.Restore(raySt);

                // Çift Katmanlı İlahi Hale
                using (Pen haloOuter = new Pen(Color.FromArgb((int)(215 * pulse), 254, 249, 195), 3.2f))
                    g.DrawEllipse(haloOuter, -42f, -76f, 84f, 84f);
                using (Pen haloInner = new Pen(Color.FromArgb(200, 186, 230, 253), 1.8f))
                    g.DrawEllipse(haloInner, -35f, -69f, 70f, 70f);

                // Dönen Geometrik Endo-Sym Işık Halkaları
                using (Pen ringP = new Pen(Color.FromArgb(145, 224, 242, 254), 1.8f))
                {
                    ringP.DashPattern = new float[] { 10f, 6f };
                    g.DrawEllipse(ringP, -84f, -94f, 168f, 168f);
                    g.DrawEllipse(ringP, -66f, -76f, 132f, 132f);
                }

                // Yukarı Süzülen Işık Parçacıkları
                for (int m = 0; m < 10; m++)
                {
                    float cycle = ((_worldTime * 0.38f + m * 0.1f) % 1f);
                    float mx = (float)(Math.Sin(m * 2.1 + _worldTime * 1.4) * (24.0 + (m % 4) * 14.0));
                    float my = 58f - cycle * 148f;
                    int mAlpha = (int)(Math.Sin(cycle * Math.PI) * 215.0);
                    if (mAlpha > 5)
                    {
                        Color mc = (m % 2 == 0)
                            ? Color.FromArgb(mAlpha, 254, 249, 195)
                            : Color.FromArgb(mAlpha, 224, 242, 254);
                        using (SolidBrush mb = new SolidBrush(mc))
                            g.FillEllipse(mb, mx - 2.2f, my - 2.2f, 4.4f, 4.4f);
                    }
                }

                // Çizme Altı Plazma İticileri
                float jetH = 22f + (float)(Math.Sin(_worldTime * 26.0) * 6.0);
                using (SolidBrush jetB = new SolidBrush(Color.FromArgb(210, 186, 230, 253)))
                {
                    g.FillPolygon(jetB, new PointF[] { new PointF(-17f, 62f), new PointF(-12f, 62f + jetH), new PointF(-7f, 62f) });
                    g.FillPolygon(jetB, new PointF[] { new PointF(7f, 62f), new PointF(12f, 62f + jetH), new PointF(17f, 62f) });
                }

                using (Pen slateP = new Pen(edgeSlate, 2.0f))
                using (SolidBrush whiteB = new SolidBrush(HexColor("#ffffff")))
                using (SolidBrush pearlB = new SolidBrush(HexColor("#f1f5f9")))
                using (SolidBrush chromeB = new SolidBrush(HexColor("#cbd5e1")))
                {
                    // Sol & Sağ Kollar
                    PointF[] leftArm = new PointF[] { new PointF(-22f, -22f), new PointF(-42f, -10f), new PointF(-48f, 8f), new PointF(-38f, 12f), new PointF(-31f, -2f), new PointF(-20f, -10f) };
                    PointF[] rightArm = new PointF[] { new PointF(22f, -22f), new PointF(42f, -10f), new PointF(48f, 8f), new PointF(38f, 12f), new PointF(31f, -2f), new PointF(20f, -10f) };
                    g.FillPolygon(pearlB, leftArm); g.DrawPolygon(slateP, leftArm);
                    g.FillPolygon(pearlB, rightArm); g.DrawPolygon(slateP, rightArm);

                    FillRoundRect(g, whiteB, -33f, -26f, 15f, 13f, 5f); DrawRoundRect(g, slateP, -33f, -26f, 15f, 13f, 5f);
                    FillRoundRect(g, whiteB, 18f, -26f, 15f, 13f, 5f); DrawRoundRect(g, slateP, 18f, -26f, 15f, 13f, 5f);

                    // Repulsör Düğümleri
                    FillRadialCircle(g, -44f, 11f, 9f * pulse, Color.White, Color.FromArgb(0, 56, 189, 248));
                    FillRadialCircle(g, 44f, 11f, 9f * pulse, Color.White, Color.FromArgb(0, 56, 189, 248));

                    // Bacaklar
                    FillRoundRect(g, pearlB, -18f, 24f, 13f, 38f, 4f); DrawRoundRect(g, slateP, -18f, 24f, 13f, 38f, 4f);
                    FillRoundRect(g, pearlB, 5f, 24f, 13f, 38f, 4f); DrawRoundRect(g, slateP, 5f, 24f, 13f, 38f, 4f);

                    // Gövde
                    PointF[] torso = new PointF[] { new PointF(-24f, -24f), new PointF(24f, -24f), new PointF(18f, 25f), new PointF(-18f, 25f) };
                    g.FillPolygon(whiteB, torso);
                    g.DrawPolygon(slateP, torso);

                    FillRoundRect(g, chromeB, -12f, 6f, 24f, 15f, 4f);
                    DrawRoundRect(g, slateP, -12f, 6f, 24f, 15f, 4f);

                    // Endo-Sym Devre Hatları
                    using (Pen cyanP = new Pen(HexColor("#38bdf8"), 1.7f))
                    {
                        g.DrawLines(cyanP, new PointF[] { new PointF(-6f, -10f), new PointF(-18f, -19f), new PointF(-36f, -6f) });
                        g.DrawLines(cyanP, new PointF[] { new PointF(6f, -10f), new PointF(18f, -19f), new PointF(36f, -6f) });
                    }

                    // Göğüs Ark Reaktörü
                    FillRadialCircle(g, 0f, -8f, 13f * pulse, Color.White, Color.FromArgb(0, 56, 189, 248));
                    g.FillEllipse(whiteB, -5.5f, -13.5f, 11f, 11f);
                    g.DrawEllipse(slateP, -5.5f, -13.5f, 11f, 11f);

                    // Miğfer
                    PointF[] helm = new PointF[]
                    {
                        new PointF(0f, -56f), new PointF(13f, -49f), new PointF(14f, -35f),
                        new PointF(7f, -25f), new PointF(-7f, -25f), new PointF(-14f, -35f), new PointF(-13f, -49f)
                    };
                    g.FillPolygon(whiteB, helm);
                    g.DrawPolygon(slateP, helm);

                    // Parlayan Göksel Gözler
                    using (SolidBrush eyeB = new SolidBrush(HexColor("#38bdf8")))
                    {
                        g.FillPolygon(eyeB, new PointF[] { new PointF(-10f, -40.5f), new PointF(-2.5f, -38f), new PointF(-9.5f, -36.8f) });
                        g.FillPolygon(eyeB, new PointF[] { new PointF(10f, -40.5f), new PointF(2.5f, -38f), new PointF(9.5f, -36.8f) });
                    }
                }
            }
            else if (domainIdx == 3)
            {
                // BÖLGE IV: THOR KOLORDUSU
                FillRadialCircle(g, 0f, -12f, 130f, Color.FromArgb((int)(96 * pulse), 125, 211, 252), Color.FromArgb(0, 0, 0, 0));
                float capeWave = (float)(Math.Sin(_worldTime * 5.0) * 10.0);
                using (Pen inkP = new Pen(ink, 2.4f))
                {
                    PointF[] cape = new PointF[] { new PointF(-26f, -24f), new PointF(26f, -24f), new PointF(48f + capeWave, 66f), new PointF(-42f + capeWave, 66f) };
                    using (SolidBrush redB = new SolidBrush(HexColor("#991b1b")))
                        g.FillPolygon(redB, cape);
                    g.DrawPolygon(inkP, cape);

                    using (SolidBrush armB = new SolidBrush(HexColor("#1e293b")))
                    {
                        FillRoundRect(g, armB, -24f, -22f, 48f, 54f, 8f);
                        DrawRoundRect(g, inkP, -24f, -22f, 48f, 54f, 8f);
                    }

                    using (SolidBrush helmB = new SolidBrush(HexColor("#94a3b8")))
                    {
                        g.FillEllipse(helmB, -16f, -54f, 32f, 32f);
                        g.DrawEllipse(inkP, -16f, -54f, 32f, 32f);
                    }

                    using (SolidBrush eyeB = new SolidBrush(HexColor("#7dd3fc")))
                    {
                        g.FillRectangle(eyeB, -8f, -40f, 6f, 3.5f);
                        g.FillRectangle(eyeB, 2f, -40f, 6f, 3.5f);
                    }

                    using (SolidBrush hammerB = new SolidBrush(HexColor("#cbd5e1")))
                    {
                        FillRoundRect(g, hammerB, 20f, -64f, 26f, 16f, 3f);
                        DrawRoundRect(g, inkP, 20f, -64f, 26f, 16f, 3f);
                    }

                    using (Pen boltP = new Pen(HexColor("#e0f2fe"), 2.5f))
                    {
                        g.DrawLines(boltP, new PointF[] { new PointF(33f, -64f), new PointF(22f, -88f), new PointF(42f, -98f), new PointF(28f, -122f) });
                    }
                }
            }
            else if (domainIdx == 4)
            {
                // BÖLGE V: ZOLA & STRUCKER
                FillRadialCircle(g, 0f, 0f, 130f, Color.FromArgb((int)(92 * pulse), 239, 68, 68), Color.FromArgb(0, 0, 0, 0));
                using (Pen inkP = new Pen(ink, 2.4f))
                using (SolidBrush zolaB = new SolidBrush(HexColor("#3f3f46")))
                using (SolidBrush screenB = new SolidBrush(HexColor("#f59e0b")))
                using (SolidBrush faceB = new SolidBrush(HexColor("#fef08a")))
                {
                    FillRoundRect(g, zolaB, -56f, -46f, 68f, 84f, 10f);
                    DrawRoundRect(g, inkP, -56f, -46f, 68f, 84f, 10f);
                    FillRoundRect(g, screenB, -46f, -30f, 48f, 52f, 6f);
                    DrawRoundRect(g, inkP, -46f, -30f, 48f, 52f, 6f);
                    g.FillRectangle(faceB, -38f, -18f, 11f, 6f);
                    g.FillRectangle(faceB, -17f, -18f, 11f, 6f);
                    g.FillRectangle(faceB, -36f, 2f, 28f, 8f);
                }
            }
            else if (domainIdx == 5)
            {
                // BÖLGE VI: ÖLÜMSÜZ IRON FIST
                FillRadialCircle(g, 0f, 0f, 125f, Color.FromArgb((int)(102 * pulse), 251, 191, 36), Color.FromArgb(0, 0, 0, 0));
                using (Pen inkP = new Pen(ink, 2.4f))
                using (SolidBrush greenB = new SolidBrush(HexColor("#065f46")))
                using (SolidBrush goldB = new SolidBrush(HexColor("#eab308")))
                {
                    FillRoundRect(g, greenB, -38f, 18f, 76f, 20f, 10f); DrawRoundRect(g, inkP, -38f, 18f, 76f, 20f, 10f);
                    FillRoundRect(g, greenB, -22f, -22f, 44f, 42f, 8f); DrawRoundRect(g, inkP, -22f, -22f, 44f, 42f, 8f);
                    g.FillEllipse(goldB, -15f, -53f, 30f, 30f); g.DrawEllipse(inkP, -15f, -53f, 30f, 30f);

                    float chiR = 13f * pulse;
                    using (SolidBrush chiB = new SolidBrush(Color.FromArgb(224, 253, 224, 71)))
                    {
                        g.FillEllipse(chiB, -34f - chiR, 2f - chiR, chiR * 2f, chiR * 2f);
                        g.FillEllipse(chiB, 34f - chiR, 2f - chiR, chiR * 2f, chiR * 2f);
                    }
                }
            }
            else if (domainIdx == 6)
            {
                // BÖLGE VII: SİMBİYOT KRALI VENOM
                FillRadialCircle(g, 0f, 6f, 130f, Color.FromArgb((int)(92 * pulse), 192, 132, 252), Color.FromArgb(0, 0, 0, 0));
                using (SolidBrush symB = new SolidBrush(HexColor("#09090b")))
                using (Pen purpP = new Pen(HexColor("#a855f7"), 2.2f))
                {
                    PointF[] body = new PointF[] { new PointF(-64f, 68f), new PointF(-44f, -22f), new PointF(0f, -54f), new PointF(44f, -22f), new PointF(64f, 68f) };
                    g.FillPolygon(symB, body);
                    g.DrawPolygon(purpP, body);

                    using (SolidBrush whiteB = new SolidBrush(HexColor("#f8fafc")))
                    {
                        g.FillEllipse(whiteB, -10f, 0f, 20f, 32f);
                        g.FillPolygon(whiteB, new PointF[] { new PointF(-28f, -28f), new PointF(-12f, -34f), new PointF(-5f, -16f) });
                        g.FillPolygon(whiteB, new PointF[] { new PointF(28f, -28f), new PointF(12f, -34f), new PointF(5f, -16f) });
                        g.FillPolygon(whiteB, new PointF[] { new PointF(-26f, -6f), new PointF(0f, 12f), new PointF(26f, -6f), new PointF(0f, 2f) });
                    }
                }
            }
            else if (domainIdx == 7)
            {
                // BÖLGE VIII: MAGNETO & PROFESÖR X
                FillRadialCircle(g, 0f, -6f, 130f, Color.FromArgb((int)(96 * pulse), 244, 114, 182), Color.FromArgb(0, 0, 0, 0));
                using (Pen inkP = new Pen(ink, 2.2f))
                using (SolidBrush capeB = new SolidBrush(HexColor("#6b21a8")))
                using (SolidBrush magB = new SolidBrush(HexColor("#be123c")))
                {
                    PointF[] cape = new PointF[] { new PointF(-48f, -22f), new PointF(-4f, -22f), new PointF(8f, 48f), new PointF(-60f, 48f) };
                    g.FillPolygon(capeB, cape); g.DrawPolygon(inkP, cape);
                    FillRoundRect(g, magB, -42f, -20f, 32f, 38f, 6f); DrawRoundRect(g, inkP, -42f, -20f, 32f, 38f, 6f);
                    g.FillEllipse(magB, -40f, -50f, 28f, 28f); g.DrawEllipse(inkP, -40f, -50f, 28f, 28f);
                }
                using (SolidBrush xavB = new SolidBrush(Color.FromArgb(180, 2, 132, 199)))
                {
                    g.FillEllipse(xavB, 34f, -46f, 24f, 24f);
                    FillRoundRect(g, xavB, 32f, -20f, 28f, 36f, 8f);
                }
            }
            else if (domainIdx == 8)
            {
                // BÖLGE IX: NOVA PRIME
                FillRadialCircle(g, 0f, -10f, 130f, Color.FromArgb((int)(108 * pulse), 250, 204, 21), Color.FromArgb(0, 0, 0, 0));
                using (Pen inkP = new Pen(ink, 2.4f))
                using (SolidBrush blueB = new SolidBrush(HexColor("#1e3a8a")))
                using (SolidBrush goldB = new SolidBrush(HexColor("#eab308")))
                {
                    FillRoundRect(g, blueB, -24f, -22f, 48f, 52f, 10f); DrawRoundRect(g, inkP, -24f, -22f, 48f, 52f, 10f);
                    g.FillEllipse(goldB, -16f, -54f, 32f, 32f); g.DrawEllipse(inkP, -16f, -54f, 32f, 32f);
                    using (SolidBrush eyes = new SolidBrush(HexColor("#fef9c3")))
                    {
                        g.FillRectangle(eyes, -8f, -38f, 6f, 3.5f);
                        g.FillRectangle(eyes, 2f, -38f, 6f, 3.5f);
                    }
                }
            }
            else
            {
                // BÖLGE X: TANRI İMPARATOR DOOM
                FillRadialCircle(g, 0f, -10f, 140f, Color.FromArgb((int)(122 * pulse), 255, 255, 255), Color.FromArgb(0, 0, 0, 0));
                using (Pen haloP = new Pen(HexColor("#fde047"), 3f))
                    g.DrawEllipse(haloP, -46f, -74f, 92f, 92f);

                using (Pen inkP = new Pen(ink, 2.4f))
                using (SolidBrush whiteB = new SolidBrush(HexColor("#f8fafc")))
                using (SolidBrush maskB = new SolidBrush(HexColor("#e2e8f0")))
                {
                    PointF[] robe = new PointF[] { new PointF(-58f, 68f), new PointF(-36f, -36f), new PointF(0f, -66f), new PointF(36f, -36f), new PointF(58f, 68f) };
                    g.FillPolygon(whiteB, robe); g.DrawPolygon(inkP, robe);

                    PointF[] mask = new PointF[] { new PointF(-15f, -42f), new PointF(15f, -42f), new PointF(18f, -20f), new PointF(11f, -6f), new PointF(-11f, -6f), new PointF(-18f, -20f) };
                    g.FillPolygon(maskB, mask); g.DrawPolygon(inkP, mask);

                    using (SolidBrush eyes = new SolidBrush(HexColor("#22ff7a")))
                    {
                        g.FillRectangle(eyes, -10f, -28f, 7f, 4f);
                        g.FillRectangle(eyes, 3f, -28f, 7f, 4f);
                    }
                }
            }

            g.Restore(st);
        }

        // --- BÖLGE I: KIYAMET ŞEHRİ (5 MAĞLUP SÜPER KAHRAMAN VİNYETİ) ---
        private void DrawDomain0Landmark(Graphics g, int idx, float x, float groundY)
        {
            Color ink = HexColor("#090d0a");
            GraphicsState st = g.Save();
            g.TranslateTransform(x, groundY);

            using (Pen inkP = new Pen(ink, 2f))
            {
                if (idx == 0)
                {
                    // 1. Captain America & Çatlak Kalkan
                    using (SolidBrush slab = new SolidBrush(HexColor("#475569")))
                    {
                        PointF[] poly = new PointF[] { new PointF(-42f, 0f), new PointF(-36f, -42f), new PointF(14f, -40f), new PointF(22f, -18f), new PointF(28f, 0f) };
                        g.FillPolygon(slab, poly); g.DrawPolygon(inkP, poly);
                    }
                    using (SolidBrush blueB = new SolidBrush(HexColor("#1d4ed8")))
                    using (SolidBrush redB = new SolidBrush(HexColor("#dc2626")))
                    using (SolidBrush whiteB = new SolidBrush(HexColor("#f8fafc")))
                    {
                        FillRoundRect(g, blueB, -24f, -34f, 20f, 24f, 5f);
                        g.FillEllipse(redB, 28f, -36f, 24f, 36f);
                        g.FillEllipse(whiteB, 32f, -30f, 16f, 24f);
                        g.FillEllipse(redB, 35f, -25f, 10f, 14f);
                        g.FillEllipse(blueB, 37.5f, -21f, 5f, 6f);
                        g.DrawLine(inkP, 30f, -30f, 50f, -4f);
                    }
                }
                else if (idx == 1)
                {
                    // 2. Iron Man — Dumanlı Krater & Titreyen Ark Reaktörü
                    using (SolidBrush crater = new SolidBrush(HexColor("#1e293b")))
                    {
                        PointF[] poly = new PointF[] { new PointF(-48f, 0f), new PointF(-34f, -16f), new PointF(18f, -14f), new PointF(46f, 0f) };
                        g.FillPolygon(crater, poly); g.DrawPolygon(inkP, poly);
                    }
                    using (SolidBrush redB = new SolidBrush(HexColor("#dc2626")))
                    using (SolidBrush goldB = new SolidBrush(HexColor("#facc15")))
                    {
                        FillRoundRect(g, redB, -16f, -26f, 32f, 20f, 6f);
                        FillRoundRect(g, goldB, -8f, -23f, 16f, 12f, 3f);
                        g.FillEllipse(redB, 14f, -28f, 20f, 20f);
                    }
                    int flicker = (int)(Math.Max(40, 140 + Math.Sin(_worldTime * 21.0) * 110));
                    using (SolidBrush arcB = new SolidBrush(Color.FromArgb(flicker, 34, 211, 238)))
                        g.FillEllipse(arcB, -5f, -22f, 10f, 10f);
                }
                else if (idx == 2)
                {
                    // 3. Thor — Mermer Basamaklarda Kızıl Pelerin & Mjolnir
                    using (SolidBrush step1 = new SolidBrush(HexColor("#64748b")))
                    using (SolidBrush step2 = new SolidBrush(HexColor("#94a3b8")))
                    {
                        g.FillRectangle(step1, -48f, -12f, 86f, 12f); g.DrawRectangle(inkP, -48f, -12f, 86f, 12f);
                        g.FillRectangle(step2, -38f, -24f, 62f, 12f); g.DrawRectangle(inkP, -38f, -24f, 62f, 12f);
                    }
                    using (SolidBrush capeB = new SolidBrush(HexColor("#dc2626")))
                    {
                        PointF[] cape = new PointF[] { new PointF(-18f, -32f), new PointF(-46f, -4f), new PointF(14f, -8f), new PointF(6f, -30f) };
                        g.FillPolygon(capeB, cape); g.DrawPolygon(inkP, cape);
                    }
                    using (SolidBrush hamB = new SolidBrush(HexColor("#cbd5e1")))
                    {
                        FillRoundRect(g, hamB, 34f, -18f, 22f, 13f, 2.5f);
                        DrawRoundRect(g, inkP, 34f, -18f, 22f, 13f, 2.5f);
                    }
                }
                else if (idx == 3)
                {
                    // 4. Spider-Man — Bükülmüş Sokak Direği & Sarkan Ağ İpi
                    using (Pen poleP = new Pen(HexColor("#334155"), 5f))
                    {
                        g.DrawLines(poleP, new PointF[] { new PointF(-26f, 0f), new PointF(-26f, -86f), new PointF(28f, -90f) });
                    }
                    using (SolidBrush redB = new SolidBrush(HexColor("#dc2626")))
                    using (SolidBrush blueB = new SolidBrush(HexColor("#1d4ed8")))
                    {
                        FillRoundRect(g, redB, -10f, -102f, 22f, 13f, 5f);
                        g.FillEllipse(redB, 8f, -98f, 15f, 15f);
                        FillRoundRect(g, blueB, 4f, -92f, 7f, 18f, 3f);
                    }
                    float webSway = (float)(Math.Sin(_worldTime * 3.8) * 4.0);
                    using (Pen webP = new Pen(HexColor("#f8fafc"), 1.8f))
                        g.DrawLine(webP, 7.5f, -74f, 7.5f + webSway, -42f);
                }
                else
                {
                    // 5. Fantastic Four — Turuncu Kaya Yumruk & Yırtık "4" Bayrağı
                    using (SolidBrush rockB = new SolidBrush(HexColor("#f97316")))
                    using (SolidBrush flagB = new SolidBrush(HexColor("#2563eb")))
                    using (SolidBrush whiteB = new SolidBrush(HexColor("#f8fafc")))
                    {
                        FillRoundRect(g, rockB, -48f, -19f, 28f, 17f, 5f);
                        DrawRoundRect(g, inkP, -48f, -19f, 28f, 17f, 5f);
                        g.DrawLine(inkP, -2f, 0f, 3f, -64f);
                        g.FillRectangle(flagB, 3f, -62f, 30f, 20f);
                        g.DrawRectangle(inkP, 3f, -62f, 30f, 20f);
                        g.FillEllipse(whiteB, 10.5f, -59.5f, 15f, 15f);
                        using (Font f4 = new Font("Arial", 9f, FontStyle.Bold))
                        using (SolidBrush b4 = new SolidBrush(HexColor("#1d4ed8")))
                            g.DrawString("4", f4, b4, 13f, -59f);
                    }
                }
            }

            g.Restore(st);
        }

        private void DrawOtherDomainLandmark(Graphics g, int domainIdx, int idx, float x, float groundY)
        {
            Color ink = HexColor("#070b08");
            GraphicsState st = g.Save();
            g.TranslateTransform(x, groundY);

            using (Pen inkP = new Pen(ink, 2.2f))
            {
                Color c1 = domainIdx == 1 ? HexColor("#4d7c0f") :
                           domainIdx == 2 ? HexColor("#1e293b") :
                           domainIdx == 3 ? HexColor("#ca8a04") :
                           domainIdx == 4 ? HexColor("#27272a") :
                           domainIdx == 5 ? HexColor("#134e4a") :
                           domainIdx == 6 ? HexColor("#3b0764") :
                           domainIdx == 7 ? HexColor("#4c1d95") :
                           domainIdx == 8 ? HexColor("#1e3a8a") : HexColor("#065f46");

                Color c2 = _domains[domainIdx].GroundTrim;

                using (SolidBrush b1 = new SolidBrush(c1))
                using (SolidBrush b2 = new SolidBrush(c2))
                {
                    if (idx % 3 == 0)
                    {
                        FillRoundRect(g, b1, -28f, -74f, 56f, 74f, 6f);
                        DrawRoundRect(g, inkP, -28f, -74f, 56f, 74f, 6f);
                        g.FillRectangle(b2, -16f, -56f, 32f, 8f);
                    }
                    else if (idx % 3 == 1)
                    {
                        g.FillPie(b1, -36f, -36f, 72f, 72f, 180f, 180f);
                        g.DrawArc(inkP, -36f, -36f, 72f, 72f, 180f, 180f);
                        g.FillEllipse(b2, -8f, -24f, 16f, 16f);
                    }
                    else
                    {
                        g.FillRectangle(b1, -36f, -62f, 16f, 62f);
                        g.DrawRectangle(inkP, -36f, -62f, 16f, 62f);
                        g.FillRectangle(b1, 20f, -62f, 16f, 62f);
                        g.DrawRectangle(inkP, 20f, -62f, 16f, 62f);
                        g.FillRectangle(b2, -40f, -68f, 96f, 8f);
                    }
                }
            }

            g.Restore(st);
        }

        private void DrawZoneSkyline(Graphics g, int domainIdx, float groundY)
        {
            float segW = 240f;
            float farScroll = _worldScroll * 0.16f;
            int startIdx = (int)Math.Floor(farScroll / segW) - 1;
            int count = (int)Math.Ceiling(LOGICAL_WIDTH / segW) + 3;

            for (int k = 0; k < count; k++)
            {
                int idx = startIdx + k;
                float segX = idx * segW - farScroll;

                for (int sub = 0; sub < 3; sub++)
                {
                    int seed = Math.Abs(idx * 31 + sub * 17 + domainIdx * 13);
                    float sw = 54f + (seed % 24);
                    float sh = 100f + ((seed * 19) % 105);
                    float bx = segX + sub * 78f + 6f;
                    float topY = groundY - sh;

                    Color fillC = domainIdx == 0 ? HexColor("#10161e") :
                                  domainIdx == 1 ? HexColor("#1b2412") :
                                  domainIdx == 2 ? HexColor("#0c182c") :
                                  domainIdx == 3 ? HexColor("#422c12") :
                                  domainIdx == 4 ? HexColor("#161113") :
                                  domainIdx == 5 ? HexColor("#423614") :
                                  domainIdx == 6 ? HexColor("#14061f") :
                                  domainIdx == 7 ? HexColor("#1b1529") :
                                  domainIdx == 8 ? HexColor("#0b1c3d") : HexColor("#071f14");

                    using (SolidBrush sb = new SolidBrush(fillC))
                    using (Pen sp = new Pen(Color.FromArgb(90, _domains[domainIdx].GroundTrim), 1.2f))
                    {
                        g.FillRectangle(sb, bx, topY, sw, sh);
                        g.DrawRectangle(sp, bx, topY, sw, sh);
                    }

                    int flicker = (int)(110 + Math.Sin(_worldTime * 7.0 + seed) * 85);
                    using (SolidBrush winB = new SolidBrush(Color.FromArgb(Math.Max(30, Math.Min(230, flicker)), _domains[domainIdx].GroundTrim)))
                    {
                        for (float wy = topY + 22f; wy < groundY - 22f; wy += 24f)
                        {
                            g.FillRectangle(winB, bx + 10f, wy, 5f, 7f);
                            if (sw > 46f)
                                g.FillRectangle(winB, bx + sw - 16f, wy + 8f, 5f, 7f);
                        }
                    }
                }
            }
        }

        private void DrawZoneWorldLayer(Graphics g, int domainIdx, float groundY)
        {
            DrawDomainRuler(g, domainIdx);
            DrawZoneSkyline(g, domainIdx, groundY);

            float segW = 430f;
            float midScroll = _worldScroll * 0.42f;
            int startIdx = (int)Math.Floor(midScroll / segW) - 1;
            int count = (int)Math.Ceiling(LOGICAL_WIDTH / segW) + 3;

            for (int k = 0; k < count; k++)
            {
                int idx = startIdx + k;
                float segX = idx * segW - midScroll;
                int landmarkIdx = ((idx % 5) + 5) % 5;
                float lx = segX + segW * 0.5f;

                if (domainIdx == 0)
                    DrawDomain0Landmark(g, landmarkIdx, lx, groundY);
                else
                    DrawOtherDomainLandmark(g, domainIdx, landmarkIdx, lx, groundY);
            }
        }

        private void DrawBackground(Graphics g)
        {
            float groundY = LOGICAL_HEIGHT - GROUND_HEIGHT;
            BattleworldDomain prevDom = _domains[_prevZone];
            BattleworldDomain currDom = _domains[_currentZone];
            float blend = _transitionTimer > 0f ? (1f - _transitionTimer / TRANSITION_DURATION) : 1f;

            Color skyTop = LerpColor(prevDom.SkyStops[0], currDom.SkyStops[0], blend);
            Color skyBot = LerpColor(prevDom.SkyStops[3], currDom.SkyStops[3], blend);

            using (LinearGradientBrush skyGrad = new LinearGradientBrush(new PointF(0f, 0f), new PointF(0f, LOGICAL_HEIGHT), skyTop, skyBot))
            {
                g.FillRectangle(skyGrad, 0f, 0f, LOGICAL_WIDTH, LOGICAL_HEIGHT);
            }

            using (SolidBrush cb = new SolidBrush(currDom.CloudColor))
            {
                for (int i = 0; i < _clouds.Count; i++)
                {
                    CloudEntity c = _clouds[i];
                    FillRoundRect(g, cb, c.X, c.Y, c.W, c.H, 14f);
                }
            }

            DrawShatteredMoon(g);

            if (_borderPylon != null)
            {
                float splitX = Math.Max(0f, Math.Min(LOGICAL_WIDTH, _borderPylon.X));
                if (splitX > 0f)
                {
                    GraphicsState s1 = g.Save();
                    g.SetClip(new RectangleF(0f, 0f, splitX, LOGICAL_HEIGHT));
                    DrawZoneWorldLayer(g, _prevZone, groundY);
                    g.Restore(s1);
                }
                if (splitX < LOGICAL_WIDTH)
                {
                    GraphicsState s2 = g.Save();
                    g.SetClip(new RectangleF(splitX, 0f, LOGICAL_WIDTH - splitX, LOGICAL_HEIGHT));
                    DrawZoneWorldLayer(g, _currentZone, groundY);
                    g.Restore(s2);
                }
            }
            else
            {
                DrawZoneWorldLayer(g, _currentZone, groundY);
            }

            // Kıvılcımlar
            Color activeTrim = currDom.GroundTrim;
            for (int i = 0; i < _embers.Count; i++)
            {
                EmberEntity em = _embers[i];
                int alpha = Math.Max(25, Math.Min(180, (int)((0.3 + Math.Sin(em.Phase * 2.0) * 0.25) * 255.0)));
                Color ec = (i % 2 == 0) ? activeTrim : HexColor("#fbbf24");
                using (SolidBrush eb = new SolidBrush(Color.FromArgb(alpha, ec)))
                {
                    g.FillEllipse(eb, em.X - em.Size, em.Y - em.Size, em.Size * 2f, em.Size * 2f);
                }
            }
        }

        // --- DOCTOR DOOM KARAKTERİ ---
        private void DrawDoctorDoom(Graphics g)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(_doomX, _doomY);
            g.RotateTransform((float)(_doomTilt * 180.0 / Math.PI));

            Color ink = HexColor("#090d0a");

            // Çok Segmentli Dinamik Yeşil Pelerin
            using (GraphicsPath capePath = new GraphicsPath())
            {
                List<PointF> pts = new List<PointF>();
                pts.Add(new PointF(_capeNodes[0].X, _capeNodes[0].Y - 8f));
                for (int i = 1; i < _capeNodes.Length; i++)
                    pts.Add(new PointF(_capeNodes[i].X, _capeNodes[i].Y - 10f - i * 1.4f));

                PointF last = _capeNodes[_capeNodes.Length - 1];
                pts.Add(new PointF(last.X - 4f, last.Y + 18f));
                for (int i = _capeNodes.Length - 1; i >= 0; i--)
                    pts.Add(new PointF(_capeNodes[i].X, _capeNodes[i].Y + 14f + i * 1.2f));

                capePath.AddPolygon(pts.ToArray());
                using (LinearGradientBrush capeGrad = new LinearGradientBrush(new PointF(-64f, -14f), new PointF(-10f, 20f), HexColor("#022c22"), HexColor("#10b981")))
                    g.FillPath(capeGrad, capePath);
                using (Pen inkP = new Pen(ink, 2.5f))
                    g.DrawPath(inkP, capePath);
            }

            using (Pen inkP = new Pen(ink, 2.5f))
            {
                // Bacaklar & Roket Çizmeleri
                using (SolidBrush legB = new SolidBrush(HexColor("#475569")))
                {
                    FillRoundRect(g, legB, -11f, 11f, 10f, 14f, 3f); DrawRoundRect(g, inkP, -11f, 11f, 10f, 14f, 3f);
                    FillRoundRect(g, legB, 1f, 11f, 10f, 14f, 3f); DrawRoundRect(g, inkP, 1f, 11f, 10f, 14f, 3f);
                }

                float flameLen = _thrusterTimer > 0f ? 19f + (float)(_rng.NextDouble() * 8.0) : 9f + (float)(Math.Sin(_worldTime * 30.0) * 3.0);
                using (SolidBrush flameB = new SolidBrush(HexColor("#39ff14")))
                {
                    g.FillPolygon(flameB, new PointF[] { new PointF(-10f, 27f), new PointF(-6f, 27f + flameLen), new PointF(-2f, 27f) });
                    g.FillPolygon(flameB, new PointF[] { new PointF(2f, 27f), new PointF(6f, 27f + flameLen * 0.9f), new PointF(10f, 27f) });
                }

                // Koyu Zümrüt Zırhlı Gövde
                using (SolidBrush armorB = new SolidBrush(HexColor("#047857")))
                {
                    FillRoundRect(g, armorB, -14f, -7f, 26f, 21f, 6f);
                    DrawRoundRect(g, inkP, -14f, -7f, 26f, 21f, 6f);
                }

                // Kemer ve Altın Toka
                using (SolidBrush beltB = new SolidBrush(HexColor("#78350f")))
                using (SolidBrush goldB = new SolidBrush(HexColor("#facc15")))
                {
                    g.FillRectangle(beltB, -14f, 7f, 26f, 5.5f);
                    g.DrawRectangle(inkP, -14f, 7f, 26f, 5.5f);
                    g.FillRectangle(goldB, -3f, 6.5f, 7f, 6.5f);
                    g.DrawRectangle(inkP, -3f, 6.5f, 7f, 6.5f);

                    g.FillEllipse(goldB, -13.2f, -8.2f, 8.4f, 8.4f); g.DrawEllipse(inkP, -13.2f, -8.2f, 8.4f, 8.4f);
                    g.FillEllipse(goldB, 3.8f, -8.2f, 8.4f, 8.4f); g.DrawEllipse(inkP, 3.8f, -8.2f, 8.4f, 8.4f);
                }

                // İleri Uzanmış Sağ Kol ve Arkan Eldiven
                using (SolidBrush armB = new SolidBrush(HexColor("#64748b")))
                using (SolidBrush handB = new SolidBrush(HexColor("#94a3b8")))
                {
                    FillRoundRect(g, armB, 6f, -5f, 22f, 9f, 4f); DrawRoundRect(g, inkP, 6f, -5f, 22f, 9f, 4f);
                    FillRoundRect(g, handB, 22f, -6.5f, 11f, 11f, 3.5f); DrawRoundRect(g, inkP, 22f, -6.5f, 11f, 11f, 3.5f);
                }

                // Eldiven Arkan Parlaması
                bool canFire = _energy >= BLAST_COST;
                float glowR = _castTimer > 0f ? 15f : (canFire ? 8f + (float)(Math.Sin(_worldTime * 10.0) * 2.0) : 4f);
                FillRadialCircle(g, 33f, -1f, glowR,
                    canFire ? Color.FromArgb(235, 57, 255, 20) : Color.FromArgb(130, 148, 163, 184),
                    Color.FromArgb(0, 16, 185, 129));

                // Zümrüt Kapüşon & Çelik Maske
                using (SolidBrush hoodB = new SolidBrush(HexColor("#065f46")))
                {
                    g.FillEllipse(hoodB, -15f, -31f, 30f, 30f);
                    g.DrawEllipse(inkP, -15f, -31f, 30f, 30f);
                }

                PointF[] maskPts = new PointF[]
                {
                    new PointF(-6f, -24f), new PointF(10f, -24f), new PointF(13f, -14f),
                    new PointF(9f, -6f), new PointF(-4f, -6f), new PointF(-8f, -14f)
                };
                using (SolidBrush maskB = new SolidBrush(HexColor("#cbd5e1")))
                    g.FillPolygon(maskB, maskPts);
                g.DrawPolygon(inkP, maskPts);

                // Neon Yeşil Gözler
                using (SolidBrush eyeB = new SolidBrush(HexColor("#39ff14")))
                {
                    g.FillPolygon(eyeB, new PointF[] { new PointF(-3f, -17.5f), new PointF(2.5f, -16f), new PointF(-2.5f, -15f) });
                    g.FillPolygon(eyeB, new PointF[] { new PointF(10.5f, -17.5f), new PointF(5f, -16f), new PointF(10f, -15f) });
                }
            }

            g.Restore(st);
        }

        // --- GOTİK KULELER VE ALTIGEN MAVİ KALKANLAR ---
        private void DrawPipes(Graphics g)
        {
            float groundY = LOGICAL_HEIGHT - GROUND_HEIGHT;

            for (int i = 0; i < _pipes.Count; i++)
            {
                PipeEntity p = _pipes[i];
                if (p.Dusted) continue;

                float topBottom = p.GapY - p.GapHeight * 0.5f;
                float bottomTop = p.GapY + p.GapHeight * 0.5f;
                float bottomHeight = groundY - bottomTop;

                if (p.BarrierAlive)
                {
                    float bx = p.X + p.Width * 0.5f - 8f;
                    float bw = 16f;
                    float pulse = 0.78f + (float)(Math.Sin(_worldTime * 9.0 + p.X * 0.04) * 0.22);

                    using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(115 * pulse), 56, 189, 248)))
                        FillRoundRect(g, sb, bx, topBottom, bw, p.GapHeight, 5f);

                    using (Pen sp = new Pen(HexColor("#e0f2fe"), 1.6f))
                        DrawRoundRect(g, sp, bx, topBottom, bw, p.GapHeight, 5f);
                }

                if (topBottom > 0f)
                    DrawSingleGothicTower(g, p.X, 0f, p.Width, topBottom, true);

                if (bottomHeight > 0f)
                    DrawSingleGothicTower(g, p.X, bottomTop, p.Width, bottomHeight, false);
            }
        }

        private static void DrawSingleGothicTower(Graphics g, float x, float y, float w, float h, bool isTop)
        {
            using (LinearGradientBrush grad = new LinearGradientBrush(new PointF(x, y), new PointF(x + w, y), HexColor("#0f172a"), HexColor("#1e293b")))
                g.FillRectangle(grad, x, y, w, h);

            using (Pen inkP = new Pen(HexColor("#070b08"), 2.5f))
                g.DrawRectangle(inkP, x, y, w, h);

            using (SolidBrush coreB = new SolidBrush(Color.FromArgb(82, 34, 255, 122)))
                g.FillRectangle(coreB, x + w * 0.5f - 3f, y, 6f, h);

            float capH = Math.Min(24f, h);
            float capY = isTop ? y + h - capH : y;
            using (SolidBrush capB = new SolidBrush(HexColor("#1e293b")))
            using (Pen inkP = new Pen(HexColor("#070b08"), 2.5f))
            {
                FillRoundRect(g, capB, x - 5f, capY, w + 10f, capH, 4f);
                DrawRoundRect(g, inkP, x - 5f, capY, w + 10f, capH, 4f);
            }

            using (SolidBrush trimB = new SolidBrush(HexColor("#22ff7a")))
                g.FillRectangle(trimB, x - 2f, isTop ? capY + capH - 4f : capY + 2f, w + 4f, 2.5f);
        }

        private void DrawDrones(Graphics g)
        {
            for (int i = 0; i < _drones.Count; i++)
            {
                DroneEntity d = _drones[i];
                GraphicsState st = g.Save();
                g.TranslateTransform(d.X, d.Y);

                float bladeW = 22f + (float)(Math.Sin(_worldTime * 45.0 + i) * 8.0);
                using (Pen bladeP = new Pen(HexColor("#94a3b8"), 2.5f))
                    g.DrawLine(bladeP, -bladeW, -16f, bladeW, -16f);

                using (SolidBrush bodyB = new SolidBrush(HexColor("#1e293b")))
                using (Pen inkP = new Pen(HexColor("#070b08"), 2.5f))
                {
                    g.FillEllipse(bodyB, -d.Radius, -d.Radius, d.Radius * 2f, d.Radius * 2f);
                    g.DrawEllipse(inkP, -d.Radius, -d.Radius, d.Radius * 2f, d.Radius * 2f);
                }

                using (SolidBrush eyeB = new SolidBrush(HexColor("#ef4444")))
                    g.FillEllipse(eyeB, -11f, -6f, 12f, 12f);

                g.Restore(st);
            }
        }

        private void DrawProjectiles(Graphics g)
        {
            for (int i = 0; i < _projectiles.Count; i++)
            {
                ProjectileEntity proj = _projectiles[i];
                for (int t = 0; t < proj.Trail.Count; t++)
                {
                    PointF pt = proj.Trail[t];
                    float ratio = (float)(t + 1) / proj.Trail.Count;
                    float r = Math.Max(1f, proj.Radius * ratio * 0.85f);
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb((int)(ratio * 115), 34, 255, 122)))
                        g.FillEllipse(tb, pt.X - r, pt.Y - r, r * 2f, r * 2f);
                }

                FillRadialCircle(g, proj.X, proj.Y, proj.Radius * 1.9f, HexColor("#22ff7a"), Color.FromArgb(0, 16, 185, 129));
                using (SolidBrush coreB = new SolidBrush(Color.White))
                {
                    float cr = proj.Radius * 0.55f;
                    g.FillEllipse(coreB, proj.X - cr, proj.Y - cr, cr * 2f, cr * 2f);
                }
            }
        }

        private void DrawZoneGround(Graphics g, int domainIdx, float groundY)
        {
            BattleworldDomain dom = _domains[domainIdx];
            using (LinearGradientBrush gGrad = new LinearGradientBrush(new PointF(0f, groundY), new PointF(0f, LOGICAL_HEIGHT), dom.GroundTop, dom.GroundBot))
                g.FillRectangle(gGrad, 0f, groundY, LOGICAL_WIDTH, GROUND_HEIGHT);

            using (SolidBrush trimB = new SolidBrush(dom.GroundTrim))
                g.FillRectangle(trimB, 0f, groundY, LOGICAL_WIDTH, 4f);

            float segW = 120f;
            float offset = _worldScroll % segW;
            using (Pen lineP = new Pen(Color.FromArgb(22, 255, 255, 255), 1.5f))
            {
                for (float gx = -offset; gx < LOGICAL_WIDTH + segW; gx += segW)
                    g.DrawLine(lineP, gx, groundY + 4f, gx, LOGICAL_HEIGHT);
            }
        }

        private void DrawGroundAndBorder(Graphics g)
        {
            float groundY = LOGICAL_HEIGHT - GROUND_HEIGHT;
            if (_borderPylon != null)
            {
                float splitX = Math.Max(0f, Math.Min(LOGICAL_WIDTH, _borderPylon.X));
                if (splitX > 0f)
                {
                    GraphicsState s1 = g.Save();
                    g.SetClip(new RectangleF(0f, groundY, splitX, GROUND_HEIGHT));
                    DrawZoneGround(g, _prevZone, groundY);
                    g.Restore(s1);
                }
                if (splitX < LOGICAL_WIDTH)
                {
                    GraphicsState s2 = g.Save();
                    g.SetClip(new RectangleF(splitX, groundY, LOGICAL_WIDTH - splitX, GROUND_HEIGHT));
                    DrawZoneGround(g, _currentZone, groundY);
                    g.Restore(s2);
                }

                // Latveria Sınır Pilonu
                float bx = _borderPylon.X;
                BattleworldDomain dom = _domains[_borderPylon.ZoneIndex];
                using (Pen beamP = new Pen(HexColor("#22ff7a"), 3.5f))
                {
                    beamP.DashPattern = new float[] { 4f, 2.5f };
                    g.DrawLine(beamP, bx, 0f, bx, groundY - 120f);
                }

                PointF[] pylonPoly = new PointF[]
                {
                    new PointF(bx - 20f, groundY), new PointF(bx - 11f, groundY - 120f),
                    new PointF(bx + 11f, groundY - 120f), new PointF(bx + 20f, groundY)
                };
                using (SolidBrush pb = new SolidBrush(HexColor("#0f172a")))
                using (Pen inkP = new Pen(HexColor("#070b08"), 2.5f))
                {
                    g.FillPolygon(pb, pylonPoly);
                    g.DrawPolygon(inkP, pylonPoly);
                }

                using (SolidBrush boxB = new SolidBrush(Color.FromArgb(240, 6, 14, 10)))
                using (Pen boxP = new Pen(dom.BorderColor, 2f))
                {
                    FillRoundRect(g, boxB, bx - 112f, groundY - 166f, 224f, 38f, 8f);
                    DrawRoundRect(g, boxP, bx - 112f, groundY - 166f, 224f, 38f, 8f);
                }

                using (Font fSmall = new Font("Arial", 7.5f, FontStyle.Bold))
                using (Font fTitle = new Font("Arial", 9f, FontStyle.Bold))
                using (SolidBrush greenB = new SolidBrush(HexColor("#22ff7a")))
                using (SolidBrush goldB = new SolidBrush(HexColor("#fef08a")))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center })
                {
                    g.DrawString("BATTLEWORLD SINIRI", fSmall, greenB, bx, groundY - 161f, sf);
                    g.DrawString(dom.ShortName, fTitle, goldB, bx, groundY - 146f, sf);
                }
            }
            else
            {
                DrawZoneGround(g, _currentZone, groundY);
            }
        }

        private void DrawParticlesAndTexts(Graphics g)
        {
            for (int i = 0; i < _particles.Count; i++)
            {
                ParticleEntity p = _particles[i];
                int alpha = Math.Max(0, Math.Min(255, (int)((p.Life / p.MaxLife) * 255f)));
                using (SolidBrush pb = new SolidBrush(Color.FromArgb(alpha, p.Color)))
                {
                    if (p.Shard)
                    {
                        GraphicsState st = g.Save();
                        g.TranslateTransform(p.X, p.Y);
                        g.RotateTransform((float)(p.Rot * 180.0 / Math.PI));
                        g.FillPolygon(pb, new PointF[]
                        {
                            new PointF(0f, -p.Size), new PointF(p.Size * 0.7f, 0f),
                            new PointF(0f, p.Size), new PointF(-p.Size * 0.7f, 0f)
                        });
                        g.Restore(st);
                    }
                    else
                    {
                        float r = Math.Max(1f, p.Size);
                        g.FillEllipse(pb, p.X - r, p.Y - r, r * 2f, r * 2f);
                    }
                }
            }

            using (Font popFont = new Font("Arial", 11f, FontStyle.Bold))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center })
            {
                for (int i = 0; i < _floatingTexts.Count; i++)
                {
                    FloatingTextEntity pop = _floatingTexts[i];
                    int alpha = Math.Max(0, Math.Min(255, (int)((pop.Life / pop.MaxLife) * 255f)));
                    using (SolidBrush shadowB = new SolidBrush(Color.FromArgb(alpha, 7, 11, 8)))
                    using (SolidBrush textB = new SolidBrush(Color.FromArgb(alpha, pop.Color)))
                    {
                        g.DrawString(pop.Text, popFont, shadowB, pop.X + 1.5f, pop.Y + 1.5f, sf);
                        g.DrawString(pop.Text, popFont, textB, pop.X, pop.Y, sf);
                    }
                }
            }
        }

        // --- EKRANDA DEV INFINITY GAUNTLET ŞIKLATMA ANİMASYONU ---
        private void DrawGiantSnappingGauntlet(Graphics g)
        {
            float progress = 1f - (_gauntletSnapTimer / 1.45f); // 0..1
            float alphaRatio = progress < 0.75f ? 1f : Math.Max(0f, (1f - progress) / 0.25f);
            int alpha = Math.Max(0, Math.Min(255, (int)(alphaRatio * 245f)));

            GraphicsState st = g.Save();
            float scale = 1.0f + (float)Math.Sin(Math.Min(1f, progress * 3f) * Math.PI) * 0.22f;
            g.TranslateTransform(470f, 285f);
            g.ScaleTransform(scale, scale);

            // Kozmik Şok Dalgası Halkası
            float waveR = 40f + progress * 360f;
            int waveAlpha = Math.Max(0, Math.Min(220, (int)((1f - progress) * 220f)));
            using (Pen waveP = new Pen(Color.FromArgb(waveAlpha, 250, 204, 21), 5f))
                g.DrawEllipse(waveP, -waveR, -waveR, waveR * 2f, waveR * 2f);

            // Altın Infinity Gauntlet Silüeti
            using (SolidBrush goldMain = new SolidBrush(Color.FromArgb(alpha, 234, 179, 8)))
            using (SolidBrush goldDark = new SolidBrush(Color.FromArgb(alpha, 161, 98, 7)))
            using (Pen inkP = new Pen(Color.FromArgb(alpha, 15, 23, 42), 3f))
            {
                // Bileklik & Avuç
                FillRoundRect(g, goldDark, -34f, 18f, 68f, 44f, 8f);
                DrawRoundRect(g, inkP, -34f, 18f, 68f, 44f, 8f);

                FillRoundRect(g, goldMain, -38f, -26f, 76f, 52f, 14f);
                DrawRoundRect(g, inkP, -38f, -26f, 76f, 52f, 14f);

                // Şıklatan Orta Parmak ve Başparmak
                FillRoundRect(g, goldMain, -10f, -66f, 18f, 44f, 8f);
                DrawRoundRect(g, inkP, -10f, -66f, 18f, 44f, 8f);

                FillRoundRect(g, goldMain, -46f, -38f, 34f, 16f, 7f);
                DrawRoundRect(g, inkP, -46f, -38f, 34f, 16f, 7f);

                // Diğer Parmaklar
                FillRoundRect(g, goldDark, 10f, -48f, 14f, 26f, 6f);
                FillRoundRect(g, goldDark, 25f, -40f, 13f, 22f, 6f);

                // 6 Sonsuzluk Taşı
                Color[] stones = new Color[]
                {
                    Color.FromArgb(alpha, 250, 204, 21), // Mind (Sarı)
                    Color.FromArgb(alpha, 168, 85, 247), // Power (Mor)
                    Color.FromArgb(alpha, 59, 130, 246), // Space (Mavi)
                    Color.FromArgb(alpha, 239, 68, 68),  // Reality (Kırmızı)
                    Color.FromArgb(alpha, 249, 115, 22), // Soul (Turuncu)
                    Color.FromArgb(alpha, 34, 197, 94)   // Time (Yeşil)
                };

                // Merkez Zihin Taşı
                using (SolidBrush sb = new SolidBrush(stones[0]))
                    g.FillEllipse(sb, -10f, -10f, 20f, 20f);

                // Mafsal Taşları
                for (int s = 1; s < 5; s++)
                {
                    using (SolidBrush sb = new SolidBrush(stones[s]))
                        g.FillEllipse(sb, -32f + (s - 1) * 18f, -22f, 11f, 11f);
                }

                // Başparmak Zaman Taşı
                using (SolidBrush sb = new SolidBrush(stones[5]))
                    g.FillEllipse(sb, -34f, -34f, 10f, 10f);

                // Parmak Ucu Şıklatma Kıvılcımı
                if (progress < 0.45f)
                {
                    FillRadialCircle(g, -12f, -52f, 36f * (1f - progress * 2f), Color.White, Color.FromArgb(0, 250, 204, 21));
                }
            }

            g.Restore(st);
        }

        // --- HUD VE SAĞ ÜST INFINITY GAUNTLET DAİRESİ ---
        private void DrawHUD(Graphics g)
        {
            BattleworldDomain dom = _domains[_currentZone];
            Color panelBg = Color.FromArgb(222, 2, 6, 23);

            using (SolidBrush bgB = new SolidBrush(panelBg))
            using (Pen greenBorder = new Pen(Color.FromArgb(140, 34, 255, 122), 1.5f))
            using (Pen goldBorder = new Pen(Color.FromArgb(140, 245, 158, 11), 1.5f))
            using (Font fLabel = new Font("Arial", 8f, FontStyle.Bold))
            using (Font fValue = new Font("Georgia", 13f, FontStyle.Bold))
            using (Font fZone = new Font("Georgia", 9.5f, FontStyle.Bold))
            {
                // 1. Sol Üst: ARKAN ENERJİ Çubuğu
                FillRoundRect(g, bgB, 14f, 12f, 200f, 46f, 10f);
                DrawRoundRect(g, greenBorder, 14f, 12f, 200f, 46f, 10f);

                int pct = Math.Max(0, Math.Min(100, (int)Math.Round(_energy)));
                using (SolidBrush gText = new SolidBrush(HexColor("#22ff7a")))
                using (SolidBrush wText = new SolidBrush(HexColor("#ecfdf5")))
                {
                    g.DrawString("ARKAN ENERJİ", fLabel, gText, 22f, 17f);
                    g.DrawString("%" + pct, fLabel, wText, 172f, 17f);
                }

                using (SolidBrush barBg = new SolidBrush(HexColor("#0f172a")))
                    FillRoundRect(g, barBg, 22f, 35f, 184f, 13f, 4f);

                Color fillC = pct >= BLAST_COST ? HexColor("#22ff7a") : HexColor("#f59e0b");
                using (SolidBrush barFill = new SolidBrush(fillC))
                {
                    float fw = 184f * (pct / 100f);
                    if (fw > 1f)
                        FillRoundRect(g, barFill, 22f, 35f, fw, 13f, 4f);
                }

                // %35 Eşik Çizgisi
                using (Pen threshP = new Pen(Color.White, 2f))
                    g.DrawLine(threshP, 22f + 184f * 0.35f, 34f, 22f + 184f * 0.35f, 49f);

                // 2. Orta Üst: SKOR + BÖLGE & HÜKÜMDAR
                FillRoundRect(g, bgB, 228f, 12f, 118f, 46f, 10f);
                DrawRoundRect(g, greenBorder, 228f, 12f, 118f, 46f, 10f);
                using (StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center })
                using (SolidBrush emB = new SolidBrush(HexColor("#34d399")))
                using (SolidBrush amB = new SolidBrush(HexColor("#fde68a")))
                {
                    g.DrawString("SKOR", fLabel, emB, 287f, 16f, sfCenter);
                    g.DrawString(_score + " / " + WIN_SCORE, fValue, amB, 287f, 31f, sfCenter);
                }

                FillRoundRect(g, bgB, 354f, 12f, 300f, 46f, 10f);
                DrawRoundRect(g, greenBorder, 354f, 12f, 300f, 46f, 10f);
                using (SolidBrush amB = new SolidBrush(HexColor("#fde68a")))
                using (SolidBrush grB = new SolidBrush(HexColor("#22ff7a")))
                {
                    g.DrawString(dom.Name, fZone, amB, 364f, 16f);
                    g.DrawString("HÜKÜMDAR: " + dom.Ruler, fLabel, grB, 364f, 36f);
                }

                // 3. Sağ Üst: REKOR + SES + INFINITY GAUNTLET DAİRESİ
                FillRoundRect(g, bgB, 666f, 12f, 88f, 46f, 10f);
                DrawRoundRect(g, goldBorder, 666f, 12f, 88f, 46f, 10f);
                using (StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center })
                using (SolidBrush am400 = new SolidBrush(HexColor("#fbbf24")))
                using (SolidBrush am200 = new SolidBrush(HexColor("#fde68a")))
                {
                    g.DrawString("REKOR", fLabel, am400, 710f, 16f, sfCenter);
                    g.DrawString(_highScore.ToString(), fValue, am200, 710f, 31f, sfCenter);
                }

                // Ses Butonu
                FillRoundRect(g, bgB, _rectMuteBtn.X, _rectMuteBtn.Y, _rectMuteBtn.Width, _rectMuteBtn.Height, 10f);
                DrawRoundRect(g, greenBorder, _rectMuteBtn.X, _rectMuteBtn.Y, _rectMuteBtn.Width, _rectMuteBtn.Height, 10f);
                using (StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center })
                using (SolidBrush muteB = new SolidBrush(_sound.Muted ? HexColor("#f87171") : HexColor("#6ee7b7")))
                {
                    g.DrawString(_sound.Muted ? "SES\nYOK" : "SES\nAÇIK", new Font("Arial", 7f, FontStyle.Bold), muteB,
                        _rectMuteBtn.X + _rectMuteBtn.Width * 0.5f, _rectMuteBtn.Y + 9f, sfCenter);
                }

                // SAĞ ÜST INFINITY GAUNTLET DAİRESİ
                DrawGauntletHudCircle(g);

                // Yeni Bölge Duyuru Bandı
                if (_bannerTimer > 0f && !string.IsNullOrEmpty(_bannerText))
                {
                    int bAlpha = Math.Max(0, Math.Min(245, (int)(Math.Min(1f, _bannerTimer) * 245f)));
                    using (SolidBrush banBg = new SolidBrush(Color.FromArgb(bAlpha, 2, 6, 23)))
                    using (Pen banP = new Pen(Color.FromArgb(bAlpha, 34, 255, 122), 1.8f))
                    using (SolidBrush banTxt = new SolidBrush(Color.FromArgb(bAlpha, 254, 240, 138)))
                    using (StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center })
                    {
                        FillRoundRect(g, banBg, 220f, 68f, 460f, 28f, 14f);
                        DrawRoundRect(g, banP, 220f, 68f, 460f, 28f, 14f);
                        g.DrawString(_bannerText, fLabel, banTxt, 450f, 75f, sfCenter);
                    }
                }

                // Sol Alt İpucu
                FillRoundRect(g, bgB, 14f, 558f, 370f, 28f, 14f);
                using (SolidBrush hintB = new SolidBrush(HexColor("#cbd5e1")))
                    g.DrawString("SPACE / TIKLA: Uçuş • F: Arkan • G: Gauntlet (20P)", fLabel, hintB, 28f, 565f);

                // Sağ Alt ARKAN PATLAMA Butonu
                using (LinearGradientBrush fireGrad = new LinearGradientBrush(_rectFireBtn, HexColor("#22ff7a"), HexColor("#fde047"), 0f))
                    FillRoundRect(g, fireGrad, _rectFireBtn.X, _rectFireBtn.Y, _rectFireBtn.Width, _rectFireBtn.Height, 10f);
                using (Pen fireBorder = new Pen(HexColor("#fef9c3"), 1.5f))
                    DrawRoundRect(g, fireBorder, _rectFireBtn.X, _rectFireBtn.Y, _rectFireBtn.Width, _rectFireBtn.Height, 10f);
                using (SolidBrush darkTxt = new SolidBrush(HexColor("#020617")))
                using (StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center })
                    g.DrawString("⚡ ARKAN PATLAMA [F / SAĞ TIK]", fLabel, darkTxt,
                        _rectFireBtn.X + _rectFireBtn.Width * 0.5f, _rectFireBtn.Y + 11f, sfCenter);
            }
        }

        private void DrawGauntletHudCircle(Graphics g)
        {
            float cx = _rectGauntletCircle.X + _rectGauntletCircle.Width * 0.5f;
            float cy = _rectGauntletCircle.Y + _rectGauntletCircle.Height * 0.5f;
            float r = _rectGauntletCircle.Width * 0.5f;

            bool isErrorShake = _gauntletErrTimer > 0f;
            bool isReady = _score >= GAUNTLET_COST;

            GraphicsState st = g.Save();
            if (isErrorShake)
            {
                // 2.5 saniyelik kırmızı titreşim animasyonu
                float shakeOffset = (float)(Math.Sin(_worldTime * 55.0) * 5.0);
                g.TranslateTransform(shakeOffset, 0f);
            }

            if (isErrorShake)
            {
                FillRadialCircle(g, cx, cy, r * 1.45f, Color.FromArgb(180, 239, 68, 68), Color.FromArgb(0, 239, 68, 68));
            }
            else if (isReady)
            {
                float pulse = 0.75f + (float)(Math.Sin(_worldTime * 6.0) * 0.25);
                FillRadialCircle(g, cx, cy, r * 1.4f, Color.FromArgb((int)(150 * pulse), 250, 204, 21), Color.FromArgb(0, 250, 204, 21));
            }

            Color circleFill = isErrorShake ? Color.FromArgb(235, 127, 29, 29) : Color.FromArgb(230, 15, 23, 42);
            Color circleBorder = isErrorShake ? HexColor("#ef4444") : (isReady ? HexColor("#facc15") : HexColor("#64748b"));

            using (SolidBrush cb = new SolidBrush(circleFill))
            using (Pen cp = new Pen(circleBorder, isErrorShake ? 3f : 2.2f))
            {
                g.FillEllipse(cb, cx - r, cy - r, r * 2f, r * 2f);
                g.DrawEllipse(cp, cx - r, cy - r, r * 2f, r * 2f);
            }

            // Daire İçerisinde Minyatür Altın Infinity Gauntlet ve 6 Taş
            using (SolidBrush goldB = new SolidBrush(isErrorShake ? HexColor("#fca5a5") : HexColor("#facc15")))
            using (SolidBrush cuffB = new SolidBrush(isErrorShake ? HexColor("#ef4444") : HexColor("#ca8a04")))
            {
                FillRoundRect(g, cuffB, cx - 8f, cy + 2f, 16f, 10f, 2f);
                FillRoundRect(g, goldB, cx - 10f, cy - 11f, 20f, 14f, 4f);
                // Parmaklar
                g.FillRectangle(goldB, cx - 9f, cy - 18f, 3.5f, 8f);
                g.FillRectangle(goldB, cx - 4.5f, cy - 20f, 3.5f, 10f);
                g.FillRectangle(goldB, cx + 0.5f, cy - 19f, 3.5f, 9f);
                g.FillRectangle(goldB, cx + 5f, cy - 17f, 3.5f, 7f);
                g.FillRectangle(goldB, cx - 14f, cy - 10f, 5f, 7f);

                // 6 Sonsuzluk Taşı
                Color[] stoneColors = new Color[]
                {
                    HexColor("#fef08a"), HexColor("#a855f7"), HexColor("#38bdf8"),
                    HexColor("#ef4444"), HexColor("#f97316"), HexColor("#22ff7a")
                };
                using (SolidBrush s0 = new SolidBrush(stoneColors[0])) g.FillEllipse(s0, cx - 3f, cy - 6f, 6f, 6f);
                using (SolidBrush s1 = new SolidBrush(stoneColors[1])) g.FillEllipse(s1, cx - 8.5f, cy - 10f, 3.5f, 3.5f);
                using (SolidBrush s2 = new SolidBrush(stoneColors[2])) g.FillEllipse(s2, cx - 4f, cy - 10.5f, 3.5f, 3.5f);
                using (SolidBrush s3 = new SolidBrush(stoneColors[3])) g.FillEllipse(s3, cx + 0.5f, cy - 10.5f, 3.5f, 3.5f);
                using (SolidBrush s4 = new SolidBrush(stoneColors[4])) g.FillEllipse(s4, cx + 5f, cy - 10f, 3.5f, 3.5f);
                using (SolidBrush s5 = new SolidBrush(stoneColors[5])) g.FillEllipse(s5, cx - 13f, cy - 8f, 3.5f, 3.5f);
            }

            // Alt Etiket: [G] 20P
            using (Font fTag = new Font("Arial", 7f, FontStyle.Bold))
            using (SolidBrush tagB = new SolidBrush(isErrorShake ? HexColor("#fecaca") : (isReady ? HexColor("#fef08a") : HexColor("#94a3b8"))))
            using (StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center })
            {
                g.DrawString("[G] 20P", fTag, tagB, cx, cy + 13f, sfCenter);
            }

            g.Restore(st);
        }

        // --- BAŞLANGIÇ, OYUN BİTTİ VE 100 PUAN ZAFER EKRANLARI ---
        private void DrawStartOverlay(Graphics g)
        {
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(215, 5, 10, 8)))
                g.FillRectangle(dim, 0f, 0f, LOGICAL_WIDTH, LOGICAL_HEIGHT);

            using (SolidBrush cardB = new SolidBrush(Color.FromArgb(242, 15, 23, 42)))
            using (Pen cardP = new Pen(HexColor("#22ff7a"), 2f))
            {
                FillRoundRect(g, cardB, 225f, 130f, 450f, 340f, 18f);
                DrawRoundRect(g, cardP, 225f, 130f, 450f, 340f, 18f);
            }

            using (StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center })
            using (Font fTitle = new Font("Georgia", 30f, FontStyle.Bold))
            using (Font fSub = new Font("Georgia", 12f, FontStyle.Bold))
            using (Font fBody = new Font("Arial", 10f, FontStyle.Regular))
            using (Font fCtrl = new Font("Arial", 9f, FontStyle.Bold))
            using (Font fBtn = new Font("Georgia", 13f, FontStyle.Bold))
            {
                using (SolidBrush titleB = new SolidBrush(HexColor("#22ff7a")))
                    g.DrawString("FLAPPY DOOM", fTitle, titleB, 450f, 156f, sfCenter);

                using (SolidBrush subB = new SolidBrush(HexColor("#fcd34d")))
                    g.DrawString("BATTLEWORLD FETHİ", fSub, subB, 450f, 206f, sfCenter);

                using (SolidBrush bodyB = new SolidBrush(HexColor("#cbd5e1")))
                    g.DrawString("Her 10 puanda Battleworld sınırını aşarak 10 krallığı ve\ngökyüzündeki baronlarını geç; 100 puana ulaş!", fBody, bodyB, 450f, 244f, sfCenter);

                using (SolidBrush ctrlBox = new SolidBrush(HexColor("#020617")))
                using (Pen ctrlP = new Pen(HexColor("#10b981"), 1.2f))
                using (SolidBrush ctrlTxt = new SolidBrush(HexColor("#22ff7a")))
                {
                    FillRoundRect(g, ctrlBox, 255f, 304f, 390f, 54f, 10f);
                    DrawRoundRect(g, ctrlP, 255f, 304f, 390f, 54f, 10f);
                    g.DrawString("SPACE / TIKLA: Uçuş  •  F / SAĞ TIK: Arkan Patlama\nG: Infinity Gauntlet Ulti (20 Puan — 5 Sütunu Siler)", fCtrl, ctrlTxt, 450f, 315f, sfCenter);
                }

                using (LinearGradientBrush btnGrad = new LinearGradientBrush(_rectStartBtn, HexColor("#22ff7a"), HexColor("#bef264"), 0f))
                    FillRoundRect(g, btnGrad, _rectStartBtn.X, _rectStartBtn.Y, _rectStartBtn.Width, _rectStartBtn.Height, 12f);
                using (SolidBrush btnTxt = new SolidBrush(HexColor("#020617")))
                    g.DrawString("OYUNA BAŞLA", fBtn, btnTxt, 450f, _rectStartBtn.Y + 15f, sfCenter);
            }
        }

        private void DrawGameOverOverlay(Graphics g)
        {
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(218, 5, 10, 8)))
                g.FillRectangle(dim, 0f, 0f, LOGICAL_WIDTH, LOGICAL_HEIGHT);

            using (SolidBrush cardB = new SolidBrush(Color.FromArgb(242, 15, 23, 42)))
            using (Pen cardP = new Pen(HexColor("#f59e0b"), 2f))
            {
                FillRoundRect(g, cardB, 225f, 120f, 450f, 360f, 18f);
                DrawRoundRect(g, cardP, 225f, 120f, 450f, 360f, 18f);
            }

            using (StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center })
            using (Font fBadge = new Font("Arial", 8.5f, FontStyle.Bold))
            using (Font fTitle = new Font("Georgia", 21f, FontStyle.Bold))
            using (Font fSub = new Font("Georgia", 10.5f, FontStyle.Bold))
            using (Font fNum = new Font("Georgia", 20f, FontStyle.Bold))
            using (Font fBtn = new Font("Georgia", 13f, FontStyle.Bold))
            {
                using (SolidBrush badgeB = new SolidBrush(HexColor("#fda4af")))
                    g.DrawString("DOOMBOT SİSTEMİ DEVRE DIŞI", fBadge, badgeB, 450f, 146f, sfCenter);

                using (SolidBrush titleB = new SolidBrush(HexColor("#fcd34d")))
                    g.DrawString("ZIRH HASAR ALDI", fTitle, titleB, 450f, 174f, sfCenter);

                using (SolidBrush boxB = new SolidBrush(HexColor("#020617")))
                {
                    FillRoundRect(g, boxB, 255f, 224f, 390f, 54f, 10f);
                    using (SolidBrush emB = new SolidBrush(HexColor("#34d399")))
                    using (SolidBrush amB = new SolidBrush(HexColor("#fde68a")))
                    {
                        g.DrawString("ULAŞILAN KRALLIK", fBadge, emB, 450f, 232f, sfCenter);
                        g.DrawString(_domains[_currentZone].Name, fSub, amB, 450f, 250f, sfCenter);
                    }

                    FillRoundRect(g, boxB, 255f, 290f, 188f, 88f, 10f);
                    FillRoundRect(g, boxB, 457f, 290f, 188f, 88f, 10f);

                    using (SolidBrush slB = new SolidBrush(HexColor("#94a3b8")))
                    using (SolidBrush wB = new SolidBrush(Color.White))
                    using (SolidBrush amB = new SolidBrush(HexColor("#fcd34d")))
                    {
                        g.DrawString("SKOR", fBadge, slB, 349f, 304f, sfCenter);
                        g.DrawString(_score.ToString(), fNum, wB, 349f, 328f, sfCenter);

                        g.DrawString("EN YÜKSEK SKOR", fBadge, amB, 551f, 304f, sfCenter);
                        g.DrawString(_highScore.ToString(), fNum, amB, 551f, 328f, sfCenter);
                    }
                }

                using (LinearGradientBrush btnGrad = new LinearGradientBrush(_rectRestartBtn, HexColor("#fcd34d"), HexColor("#22ff7a"), 0f))
                    FillRoundRect(g, btnGrad, _rectRestartBtn.X, _rectRestartBtn.Y, _rectRestartBtn.Width, _rectRestartBtn.Height, 12f);
                using (SolidBrush btnTxt = new SolidBrush(HexColor("#020617")))
                    g.DrawString("TEKRAR OYNA", fBtn, btnTxt, 450f, _rectRestartBtn.Y + 15f, sfCenter);
            }
        }

        private void DrawWinOverlay(Graphics g)
        {
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(218, 5, 10, 8)))
                g.FillRectangle(dim, 0f, 0f, LOGICAL_WIDTH, LOGICAL_HEIGHT);

            using (SolidBrush cardB = new SolidBrush(Color.FromArgb(242, 15, 23, 42)))
            using (Pen cardP = new Pen(HexColor("#22ff7a"), 2.5f))
            {
                FillRoundRect(g, cardB, 225f, 155f, 450f, 290f, 18f);
                DrawRoundRect(g, cardP, 225f, 155f, 450f, 290f, 18f);
            }

            using (StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center })
            using (Font fTitle = new Font("Georgia", 34f, FontStyle.Bold))
            using (Font fScore = new Font("Georgia", 22f, FontStyle.Bold))
            using (Font fBtn = new Font("Georgia", 13f, FontStyle.Bold))
            {
                using (SolidBrush titleB = new SolidBrush(HexColor("#22ff7a")))
                    g.DrawString("KAZANDIN!", fTitle, titleB, 450f, 190f, sfCenter);

                using (SolidBrush boxB = new SolidBrush(HexColor("#020617")))
                using (SolidBrush amB = new SolidBrush(HexColor("#fcd34d")))
                {
                    FillRoundRect(g, boxB, 275f, 270f, 350f, 68f, 12f);
                    g.DrawString("SKOR: " + WIN_SCORE, fScore, amB, 450f, 286f, sfCenter);
                }

                using (LinearGradientBrush btnGrad = new LinearGradientBrush(_rectWinRestartBtn, HexColor("#22ff7a"), HexColor("#fcd34d"), 0f))
                    FillRoundRect(g, btnGrad, _rectWinRestartBtn.X, _rectWinRestartBtn.Y, _rectWinRestartBtn.Width, _rectWinRestartBtn.Height, 12f);
                using (SolidBrush btnTxt = new SolidBrush(HexColor("#020617")))
                    g.DrawString("TEKRAR OYNA", fBtn, btnTxt, 450f, _rectWinRestartBtn.Y + 15f, sfCenter);
            }
        }

        // --- KLAVYE VE FARE KONTROLLERİ ---
        private PointF ScreenToLogical(Point clientPt)
        {
            float scaleX = ClientSize.Width / LOGICAL_WIDTH;
            float scaleY = ClientSize.Height / LOGICAL_HEIGHT;
            float scale = Math.Min(scaleX, scaleY);
            if (scale <= 0.01f) scale = 1f;

            float offsetX = (ClientSize.Width - LOGICAL_WIDTH * scale) * 0.5f;
            float offsetY = (ClientSize.Height - LOGICAL_HEIGHT * scale) * 0.5f;
            return new PointF((clientPt.X - offsetX) / scale, (clientPt.Y - offsetY) / scale);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            PointF pt = ScreenToLogical(e.Location);

            if (_state == GameState.Start)
            {
                if (_rectStartBtn.Contains(pt) || e.Button == MouseButtons.Left)
                    StartGame();
                return;
            }

            if (_state == GameState.GameOver)
            {
                if (_rectRestartBtn.Contains(pt))
                    StartGame();
                return;
            }

            if (_state == GameState.Win)
            {
                if (_rectWinRestartBtn.Contains(pt))
                    StartGame();
                return;
            }

            // Playing durumu
            if (_rectMuteBtn.Contains(pt))
            {
                _sound.ToggleMute();
                return;
            }

            if (_rectGauntletCircle.Contains(pt))
            {
                ActivateInfinityGauntlet();
                return;
            }

            if (_rectFireBtn.Contains(pt) || e.Button == MouseButtons.Right)
            {
                FireArcaneBlast();
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                Jump();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Up || e.KeyCode == Keys.W)
            {
                e.Handled = true;
                if (_state == GameState.Playing)
                    Jump();
                else if (_state == GameState.Start)
                    StartGame();
            }
            else if (e.KeyCode == Keys.F || e.KeyCode == Keys.E)
            {
                e.Handled = true;
                if (_state == GameState.Playing)
                    FireArcaneBlast();
            }
            else if (e.KeyCode == Keys.G)
            {
                e.Handled = true;
                if (_state == GameState.Playing)
                    ActivateInfinityGauntlet();
            }
            else if (e.KeyCode == Keys.Enter && _state != GameState.Playing)
            {
                e.Handled = true;
                StartGame();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _frameTimer.Stop();
                _frameTimer.Dispose();
                _sound.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
