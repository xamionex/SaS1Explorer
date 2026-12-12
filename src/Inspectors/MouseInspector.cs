using MapEdit;
using ProjectTower;
using ProjectTower.character;
using ProjectTower.director;
using ProjectTower.gamestate;
using ProjectTower.particles;
using ProjectTower.player;
using SaS1Explorer.UI;
using SaS1Explorer.Utility;
using Color = Microsoft.Xna.Framework.Color;
using Keys = Microsoft.Xna.Framework.Input.Keys;
using Vector2 = Microsoft.Xna.Framework.Vector2;

namespace SaS1Explorer.Inspectors
{
    /// <summary>Mouse inspect mode selector.</summary>
    public enum MouseInspectMode
    {
        World,
        Entities
    }

    /// <summary>
    /// Inspects objects under the mouse cursor in the game world. The game is
    /// 2D MonoGame, so "world" and "entities" both hit-test against characters
    /// and particles. Left click selects, Escape cancels.
    /// </summary>
    public class MouseInspector : PanelBase
    {
        public static MouseInspector Instance { get; private set; }

        public static bool Inspecting { get; set; }
        public static MouseInspectMode Mode { get; set; }

        private Text inspectorLabelTitle;
        private Text objNameLabel;
        private Text objPathLabel;
        private Text mousePosLabel;

        private object lastHit;
        private float timeOfLastCheck;

        public MouseInspector() : base()
        {
            Instance = this;
        }

        public static void OnDropdownSelect(int index)
        {
            switch (index)
            {
                case 0: return;
                case 1: Instance.StartInspect(MouseInspectMode.Entities); break;
                case 2: Instance.StartInspect(MouseInspectMode.World); break;
            }
        }

        public void StartInspect(MouseInspectMode mode)
        {
            Mode = mode;
            Inspecting = true;

            UIManager.SetExplorerActive(true);
            UIManager.SelectTab(4); // Mouse Inspect panel index
            SetActive(true);

            ClearHitData();
        }

        internal void ClearHitData()
        {
            lastHit = null;
            if (objNameLabel != null)
            {
                objNameLabel.text = "No hits...";
                objPathLabel.text = "";
            }
        }

        public void StopInspect()
        {
            ClearHitData();
            Inspecting = false;
            // Keep the panel visible so the user can restart; only the
            // inspecting state ends.
        }

        public bool TryUpdate()
        {
            if (Inspecting)
                UpdateInspect();

            return Inspecting;
        }

        private void UpdateInspect()
        {
            var ks = ProjectTower.gamestate.GlobalInputMgr.ks;

            if (ks.IsKeyDown(Keys.Escape))
            {
                StopInspect();
                return;
            }

            var mouse = ProjectTower.hud.MouseMgr.mLoc;
            if (mousePosLabel != null)
                mousePosLabel.text = $"<color=grey>Mouse Position:</color> ({mouse.X}, {mouse.Y})";

            if (UIManager.Clicked)
            {
                UIManager.ConsumeClick();
                object hit = HitTest(mouse);
                if (hit != null)
                {
                    InspectorManager.Inspect(hit);
                    StopInspect();
                }
                return;
            }

            // Throttle the hit test to a few times per second
            timeOfLastCheck += 0.016f;
            if (timeOfLastCheck < 0.1f)
                return;
            timeOfLastCheck = 0f;

            object hover = HitTest(mouse);
            if (hover != null && hover != lastHit)
            {
                lastHit = hover;
                SetHitLabels(hover);
            }
            else if (hover == null && lastHit != null)
            {
                lastHit = null;
                if (objNameLabel != null)
                {
                    objNameLabel.text = "No hits...";
                    objPathLabel.text = "";
                }
            }
        }

        private void SetHitLabels(object hit)
        {
            if (objNameLabel == null) return;

            if (hit is Character c)
            {
                var typeName = c.monsterIdx > -1 ? "Monster" : "Character";
                var idx = c.ID >= 0 ? c.ID : -1;
                objNameLabel.text = $"{typeName} (id {idx})";
                objPathLabel.text = $"loc: ({c.loc.X:0}, {c.loc.Y:0})  hp: {c.hp:0}  state: {c.state}";
            }
            else
            {
                objNameLabel.text = SignatureHighlighter.Parse(hit.GetActualType(), false);
                objPathLabel.text = hit.ToString();
            }
        }

        /// <summary>
        /// Finds the character or particle closest to the mouse position
        /// (within a tolerance radius).
        /// </summary>
        private object HitTest(Vector2 mouseScreenPos)
        {
            if (Game1.game == null || CharMgr.character == null)
                return null;

            var device = UIManager.Device;
            if (device == null)
                return null;

            if (TryGetSplitPlayers(out Player leftPlayer, out Player rightPlayer))
            {
                float halfWidthPixels = device.Viewport.Width / 2f;
                bool rightHalf = mouseScreenPos.X >= halfWidthPixels;
                Player camPlayer = rightHalf ? rightPlayer : leftPlayer;
                var localMouse = new Vector2(
                    mouseScreenPos.X - (rightHalf ? halfWidthPixels : 0f),
                    mouseScreenPos.Y);

                ScrollState saved = SaveScrollState();
                try
                {
                    SetSplitCamera(camPlayer.camMgr);
                    float splitScale = device.Viewport.Height / Math.Max(1f, ScrollManager.screenSize.Y);
                    return HitTestWorld(localMouse, splitScale);
                }
                finally
                {
                    RestoreScrollState(saved);
                }
            }

            float scale = device.Viewport.Height / Math.Max(1f, ScrollManager.screenSize.Y);
            return HitTestWorld(mouseScreenPos, scale);
        }

        private object HitTestWorld(Vector2 mouseScreenPos, float scale)
        {
            float bestDist = 90000f;
            object best = null;

            // Characters
            var chars = CharMgr.character;
            if (chars != null)
            {
                foreach (var c in chars)
                {
                    if (c == null || !c.exists) continue;

                    try
                    {
                        var screenLoc = ScrollManager.GetScreenLoc(c.loc, 0) * scale;
                        float dx = screenLoc.X - mouseScreenPos.X;
                        float dy = screenLoc.Y - mouseScreenPos.Y;
                        float dist = dx * dx + dy * dy;
                        if (dist < bestDist && dist < 14400f) // 120px radius
                        {
                            bestDist = dist;
                            best = c;
                        }
                    }
                    catch
                    {
                        // skip
                    }
                }
            }

            // Particles (coarse: only check a subset via particleList positions)
            var lists = ParticleManager.particleList;
            if (lists != null)
            {
                foreach (var list in lists)
                {
                    if (list == null) continue;
                    try
                    {
                        foreach (var p in list.particle)
                        {
                            if (p == null || !p.exists) continue;
                            var screenLoc = ScrollManager.GetScreenLoc(p.loc, 0) * scale;
                            float dx = screenLoc.X - mouseScreenPos.X;
                            float dy = screenLoc.Y - mouseScreenPos.Y;
                            float dist = dx * dx + dy * dy;
                            if (dist < bestDist && dist < 6400f) // 80px radius
                            {
                                bestDist = dist;
                                best = p;
                            }
                        }
                    }
                    catch
                    {
                        // skip
                    }
                }
            }

            return best;
        }

        private static bool TryGetSplitPlayers(out Player leftPlayer, out Player rightPlayer)
        {
            leftPlayer = null;
            rightPlayer = null;

            if (!GameStateManager.splitScreenCoopMode)
                return false;

            int coop = GameStateManager.coopPlayerIdx;
            if (coop < 0 || PlayerMgr.player == null || coop >= PlayerMgr.player.Length)
                return false;

            Player p1 = GameStateManager.GetMainPlayer();
            Player p2 = PlayerMgr.player[coop];
            if (p1?.camMgr == null || p2?.camMgr == null)
                return false;

            leftPlayer = p1;
            rightPlayer = p2;
            return true;
        }

        private struct ScrollState
        {
            public Vector2 ScreenSize;
            public Vector2 Scroll;
            public float Zoom;
            public Vector2 TopLeft;
            public Vector2 BottomRight;
        }

        private static ScrollState SaveScrollState()
        {
            return new ScrollState
            {
                ScreenSize = ScrollManager.screenSize,
                Scroll = ScrollManager.scroll,
                Zoom = ScrollManager.zoom,
                TopLeft = ScrollManager.tL,
                BottomRight = ScrollManager.bR
            };
        }

        private static void RestoreScrollState(ScrollState state)
        {
            ScrollManager.screenSize = state.ScreenSize;
            ScrollManager.scroll = state.Scroll;
            ScrollManager.zoom = state.Zoom;
            ScrollManager.UpdateCannedValues();
            ScrollManager.tL = state.TopLeft;
            ScrollManager.bR = state.BottomRight;
        }

        private static void SetSplitCamera(CamMgr cam)
        {
            if (cam == null || ScrollManager.totalScreenSize.X <= 1f)
                return;

            ScrollManager.screenSize = new Vector2(
                ScrollManager.totalScreenSize.X / 2f,
                ScrollManager.totalScreenSize.Y);
            ScrollManager.scroll = cam.scroll;
            ScrollManager.zoom = cam.zoom;
            ScrollManager.UpdateCannedValues();
            ScrollManager.tL = ScrollManager.GetRealLoc(Vector2.Zero, 1f);
            ScrollManager.bR = ScrollManager.GetRealLoc(ScrollManager.screenSize, 1f);
        }

        public override void Construct()
        {
            var inspectContent = new UIObject("InspectContent", ContentRoot);
            inspectContent.Rect = new UIRect(10, 10, 900, 340);

            inspectorLabelTitle = UIFactory.CreateLabel(inspectContent, "InspectLabel", "Inspect under mouse",
                TextAnchor.MiddleCenter);
            inspectorLabelTitle.gameObject.Rect = new UIRect(0, 0, 900, 30);

            // Start / stop buttons
            var startBtn = UIFactory.CreateButton(inspectContent, "StartButton", "Start Inspect",
                new Color(0.2f, 0.3f, 0.2f));
            startBtn.GameObject.Rect = new UIRect(0, 34, 180, 28);
            startBtn.OnClick += () => StartInspect(MouseInspectMode.Entities);

            var stopBtn = UIFactory.CreateButton(inspectContent, "StopButton", "Stop",
                new Color(0.3f, 0.2f, 0.2f));
            stopBtn.GameObject.Rect = new UIRect(190, 34, 120, 28);
            stopBtn.OnClick += StopInspect;

            mousePosLabel = UIFactory.CreateLabel(inspectContent, "MousePosLabel", "Mouse Position:",
                TextAnchor.MiddleLeft);
            mousePosLabel.gameObject.Rect = new UIRect(0, 70, 900, 26);

            objNameLabel = UIFactory.CreateLabel(inspectContent, "HitLabelObj", "No hits...",
                TextAnchor.MiddleLeft);
            objNameLabel.gameObject.Rect = new UIRect(0, 102, 900, 26);

            objPathLabel = UIFactory.CreateLabel(inspectContent, "PathLabel", "", TextAnchor.MiddleLeft);
            objPathLabel.gameObject.Rect = new UIRect(0, 132, 900, 60);

            // Instructions
            var info = UIFactory.CreateLabel(inspectContent, "InfoLabel",
                "Start inspect, then move the mouse over the world. Left click to inspect the object under the cursor. Escape cancels.",
                TextAnchor.MiddleLeft, Color.Gray);
            info.gameObject.Rect = new UIRect(0, 200, 900, 60);

            SetActive(false);
        }
    }
}
