using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using PuffPirates.Boats;
using PuffPirates.Networking;
using PuffPirates.Players;
using PuffPirates.CameraRig;
using PuffPirates.Systems;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FartCaptain
{
    [BepInPlugin(Id, "FART // CAPTAIN", "1.0.3")]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Id = "local.farttogether.fartcaptain";
        internal static Plugin Instance;
        internal bool Armed, AllBoats, Infinite, Shield, Instant;
        internal float Power = 1, Speed = 1, Spin;
        internal bool Visible;
        private Harmony harmony;
        private bool wasHost, cursorSaved;
        private CursorLockMode oldLock;
        private bool oldCursor;
        internal bool SmokeGasHeld;
        private Rect window = new Rect(32, 42, 570, 730);
        private GUIStyle title, label, small, button, heading;
        private Texture2D background, tile;
        private Font font;
        private string notice = "F8 — открыть панель. Создай своё лобби.";
        private float noticeUntil;
        private float turnInput;
        private readonly Dictionary<NetworkBoat, Pose> anchors = new Dictionary<NetworkBoat, Pose>();
        private readonly Dictionary<Rigidbody, float> angularLimits = new Dictionary<Rigidbody, float>();
        internal Settings Applied = new Settings();
        private long tickCount, thrustCount;
        private float lastBaseForce, lastBoostForce, lastThrustTime = -100, nextDiagnostic;
        internal sealed class Settings
        {
            internal bool Armed, AllBoats, Infinite, Shield, Instant;
            internal float Power = 1, Speed = 1, Spin;
        }
        internal static bool Host => FishNet.InstanceFinder.IsHostStarted;
        internal static bool Live => Instance != null && Instance.Applied.Armed && Host;
        internal static NetworkBoat LocalBoat()
        {
            var player = PiratePlayer.Local;
            if (player != null && player.IsOwner && player.BoatIndex >= 0 && player.Boat != null) return player.Boat;
            foreach (var candidate in PiratePlayer.Active)
                if (candidate != null && candidate.IsOwner && candidate.BoatIndex >= 0 && candidate.Boat != null) return candidate.Boat;
            return NetworkBoat.All.FirstOrDefault(b => b != null && b.IsLocalBoat);
        }
        internal static bool Selected(NetworkBoat boat) => Live && boat != null && boat.IsServerInitialized &&
            (Instance.Applied.AllBoats || LocalBoat() == boat);
        internal static bool Selected(PirateGas gas) => gas != null && gas.IsServerInitialized && Selected(gas.GetComponent<PiratePlayer>()?.Boat);

        private void Awake()
        {
            Instance = this;
            try
            {
                harmony = new Harmony(Id);
                harmony.PatchAll(typeof(Plugin).Assembly);
                Logger.LogInfo("FART // CAPTAIN 1.0.3 loaded. F8 panel/apply. Host authority: FishNet.IsHostStarted.");
                if (Environment.GetCommandLineArgs().Contains("-fartcaptain-selftest")) StartCoroutine(RuntimeSmoke.Run(this));
            }
            catch (Exception e)
            {
                harmony?.UnpatchSelf();
                Logger.LogError("Patch validation failed; plugin disabled: " + e);
                enabled = false;
            }
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f8Key.wasPressedThisFrame) { if (Visible) ApplyAndPlay(); else SetVisible(true); }
            if (keyboard != null && keyboard.f10Key.wasPressedThisFrame) Reset();
            if (Visible && keyboard != null && keyboard.escapeKey.wasPressedThisFrame) SetVisible(false);
            if (wasHost && !Host) { Reset(); anchors.Clear(); Say("Сессия завершена. Модификаторы сброшены."); }
            wasHost = Host;
            if (Host && Time.unscaledTime >= nextDiagnostic)
            {
                nextDiagnostic = Time.unscaledTime + 10;
                var local = LocalBoat();
                Logger.LogInfo($"Host={Host} armed={Applied.Armed} race={RaceState.Instance != null && RaceState.Instance.CanMove} localBoat={(local != null ? local.BoatIndex : -1)} selectedTicks={tickCount} thrustCalls={thrustCount} boost={lastBoostForce:F1} fuel={Applied.Infinite}");
            }
            RestoreAngularLimits(false);
            foreach (var key in anchors.Keys.Where(b => b == null || !b.IsSpawned).ToArray()) anchors.Remove(key);
            turnInput = 0;
            if (Live && !Visible && keyboard != null)
            {
                turnInput = (keyboard.lKey.isPressed ? 1 : 0) - (keyboard.jKey.isPressed ? 1 : 0);
                if (keyboard.f6Key.wasPressedThisFrame) Impulse(0, 1, "Импульс вперёд");
                if (keyboard.numpad8Key.wasPressedThisFrame) Impulse(0, 1, "Импульс вперёд");
                if (keyboard.numpad2Key.wasPressedThisFrame) Impulse(0, -1, "Импульс назад");
                if (keyboard.numpad4Key.wasPressedThisFrame) Impulse(-1, 0, "Импульс влево");
                if (keyboard.numpad6Key.wasPressedThisFrame) Impulse(1, 0, "Импульс вправо");
                if (keyboard.numpad7Key.wasPressedThisFrame) Impulse(-1, 1, "Импульс вперёд-влево");
                if (keyboard.numpad9Key.wasPressedThisFrame) Impulse(1, 1, "Импульс вперёд-вправо");
                if (keyboard.numpad1Key.wasPressedThisFrame) Impulse(-1, -1, "Импульс назад-влево");
                if (keyboard.numpad3Key.wasPressedThisFrame) Impulse(1, -1, "Импульс назад-вправо");
                if (keyboard.numpad5Key.wasPressedThisFrame) Hop();
                if (keyboard.f7Key.wasPressedThisFrame) Brake();
            }
        }

        private void LateUpdate()
        {
            if (Visible) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        }

        private void SetVisible(bool value)
        {
            if (Visible == value) return;
            Visible = value;
            if (value)
            {
                oldLock = Cursor.lockState; oldCursor = Cursor.visible; cursorSaved = true;
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            }
            else if (cursorSaved)
            {
                Cursor.lockState = oldLock; Cursor.visible = oldCursor; cursorSaved = false;
            }
        }

        private void ApplyAndPlay()
        {
            if (!Host) { SetVisible(false); return; }
            Armed = true;
            Applied = new Settings { Armed = true, AllBoats = AllBoats, Infinite = Infinite, Shield = Shield,
                Instant = Instant, Power = Power, Speed = Speed, Spin = Spin };
            Say($"Применено: газ ×{Power:F1}, скорость ×{Speed:F1}, бесконечный газ {(Infinite ? "ВКЛ" : "ВЫКЛ")}. Газ: ЛКМ или H.");
            SetVisible(false);
        }

        internal void Reset()
        {
            Armed = AllBoats = Infinite = Shield = Instant = false;
            Applied = new Settings();
            Power = Speed = 1; Spin = turnInput = 0;
            RestoreAngularLimits(true);
            Say("Сброс: обычная физика. Панель выключена.");
        }

        private void RestoreAngularLimits(bool all)
        {
            foreach (var item in angularLimits.ToArray())
            {
                if (item.Key == null) { angularLimits.Remove(item.Key); continue; }
                if (!all && Selected(item.Key.GetComponent<NetworkBoat>()) &&
                    (Mathf.Abs(Applied.Spin) > .01f || Mathf.Abs(turnInput) > .01f)) continue;
                item.Key.maxAngularVelocity = item.Value;
                var angular = item.Key.angularVelocity; angular.y = 0; item.Key.angularVelocity = angular;
                angularLimits.Remove(item.Key);
            }
        }

        private void Say(string message)
        {
            notice = message; noticeUntil = Time.unscaledTime + 5;
            Logger.LogInfo(message);
        }

        private static Vector3 Forward(NetworkBoat boat)
        {
            var camera = Camera.main;
            var direction = Vector3.ProjectOnPlane(camera != null ? camera.transform.forward : boat.transform.forward, Vector3.up);
            return direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
        }

        private void Impulse(float side, float forward, string name) => Action(name, b =>
        {
            var direction = b.transform.right * side + b.transform.forward * forward;
            if (direction.sqrMagnitude > .001f)
                b.Rigidbody.AddForce(direction.normalized * 12, ForceMode.VelocityChange);
        });

        private void Hop() => Action("Подпрыгивание", b =>
            b.Rigidbody.AddForce(Vector3.up * 5, ForceMode.VelocityChange));

        private void Action(string name, Action<NetworkBoat> action)
        {
            if (Visible && Host) ApplyAndPlay();
            if (!Live || RaceState.Instance == null || !RaceState.Instance.CanMove) { Say("Нужен активный матч. Нажми «Применить и играть»."); return; }
            int count = 0;
            foreach (var boat in NetworkBoat.All.ToArray())
            {
                if (!Selected(boat) || boat.IsDead || boat.Rigidbody == null || boat.Rigidbody.isKinematic) continue;
                action(boat); count++;
            }
            Say(count == 0 ? "Нет доступной лодки. Начни матч." : name + " · лодок: " + count);
        }

        private void Brake() => Action("Тормоз", b => { b.Rigidbody.linearVelocity = Vector3.zero; b.Rigidbody.angularVelocity = Vector3.zero; });

        internal static void Tick(BoatPhysicsController controller)
        {
            var boat = controller.GetComponent<NetworkBoat>();
            if (!Selected(boat) || boat.IsDead || RaceState.Instance == null || !RaceState.Instance.CanMove) return;
            Instance.tickCount++;
            var rb = boat.Rigidbody;
            if (rb == null || rb.isKinematic) return;
            float yaw = Instance.Applied.Spin + Instance.turnInput * 90;
            if (Mathf.Abs(yaw) > 0.01f)
            {
                var angular = rb.angularVelocity;
                angular.y = Mathf.MoveTowards(angular.y, Mathf.Clamp(yaw, -180, 180) * Mathf.Deg2Rad, 3 * (float)controller.TimeManager.TickDelta);
                if (!Instance.angularLimits.ContainsKey(rb)) Instance.angularLimits.Add(rb, rb.maxAngularVelocity);
                rb.maxAngularVelocity = Mathf.Max(rb.maxAngularVelocity, 13);
                rb.angularVelocity = angular;
            }
            if (Instance.Applied.Infinite)
                foreach (var player in PiratePlayer.Active)
                    if (player != null && player.BoatIndex == boat.BoatIndex && player.Gas != null)
                    {
                        player.Gas._svGasEnergy.Value = player.Gas.MaxGas;
                        player.Gas._svGasDepleted.Value = false;
                        player.Gas._svRegenDelayTimer.Value = 0;
                    }
        }

        internal static void Thrust(Rigidbody body, Vector3 force, Vector3 position, ForceMode mode)
        {
            var boat = body.GetComponent<NetworkBoat>();
            body.AddForceAtPosition(force, position, mode);
            if (!Selected(boat)) return;
            // Preserve vanilla torque. Extra power is applied at the centre of mass,
            // otherwise boosted taps can violently spin the shared boat and every passenger camera.
            float extra = ApplyBoost(body, force, Instance.Applied.Power, mode);
            Instance.thrustCount++; Instance.lastBaseForce = force.magnitude;
            Instance.lastBoostForce = extra; Instance.lastThrustTime = Time.unscaledTime;
        }

        internal static float ApplyBoost(Rigidbody body, Vector3 force, float power, ForceMode mode)
        {
            float extra = FlightMath.ExtraThrust(force.magnitude, power, body.mass, mode == ForceMode.Impulse);
            body.AddForce(force.normalized * extra, mode);
            return extra;
        }

        internal void SmokeLog(string message)
        {
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FartCaptain-runtime-selftest.txt"), message + Environment.NewLine);
            Logger.LogInfo(message);
        }
        internal long SmokeThrustCount => thrustCount;
        internal float SmokeBoostForce => lastBoostForce;
        internal void SmokeApply() => ApplyAndPlay();

        private void MakeStyles()
        {
            if (label != null) return;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Arial" }, 16);
            background = Texture(new Color(0.025f, 0.045f, 0.065f, 0.98f));
            tile = Texture(new Color(0.08f, 0.15f, 0.18f, 1));
            label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, richText = true };
            label.normal.textColor = new Color(.82f, .92f, .93f);
            title = new GUIStyle(label) { fontSize = 29, fontStyle = FontStyle.Bold };
            title.normal.textColor = new Color(.39f, 1, .68f);
            small = new GUIStyle(label) { fontSize = 12, wordWrap = true };
            heading = new GUIStyle(label) { fontSize = 12, fontStyle = FontStyle.Bold };
            heading.normal.textColor = new Color(.39f, 1, .68f);
            button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 14, fixedHeight = 32 };
            button.normal.background = tile;
            button.normal.textColor = Color.white;
            button.hover.textColor = new Color(.39f, 1, .68f);
        }

        private static Texture2D Texture(Color color)
        {
            var texture = new Texture2D(1, 1); texture.SetPixel(0, 0, color); texture.Apply(); return texture;
        }

        private void OnGUI()
        {
            MakeStyles();
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1280f, Screen.height / 780f), .45f, 1.6f);
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, Vector3.one * scale);
            float width = Screen.width / scale, height = Screen.height / scale;
            GUI.Label(new Rect(18, 12, 720, 24), "FART // CAPTAIN   <color=#64ffae>" + (Live ? "ARMED" : "STANDBY") + "</color>   F8 панель · F10 сброс", small);
            if (Visible)
            {
                window.x = Mathf.Clamp(window.x, 0, Mathf.Max(0, width - window.width));
                window.y = Mathf.Clamp(window.y, 35, Mathf.Max(35, height - window.height));
                window = GUI.Window(0x474153, window, DrawWindow, "", new GUIStyle { normal = { background = background } });
            }
            else if (Time.unscaledTime < noticeUntil) GUI.Label(new Rect(18, 40, 850, 30), notice, label);
            GUI.matrix = previous;
        }

        private void DrawWindow(int id)
        {
            GUILayout.BeginArea(new Rect(22, 16, 526, 702));
            GUILayout.Label("FART // CAPTAIN", title);
            GUILayout.Label("ПУК-КАПИТАН / панель газового хаоса", small);
            GUILayout.Label("HOST CONTROL TERMINAL  /  v1.0.3", heading);
            GUILayout.Space(8);
            GUILayout.Label(Host ? "<color=#64ffae>● ХОСТ ПОДТВЕРЖДЁН</color>  /  " + (RaceState.Instance != null && RaceState.Instance.CanMove ? "МАТЧ" : "ЛОББИ") : "<color=#ffbb66>● ОЖИДАНИЕ СВОЕГО ЛОББИ</color>", label);
            GUILayout.Label("F8 применить · Esc закрыть · F10 сброс · J/L поворот · Num5 подпрыгнуть", small);
            GUILayout.Space(8);
            GUI.enabled = Host;
            if (GUILayout.Button("ПРИМЕНИТЬ И ИГРАТЬ [F8] · ГАЗ: ЛКМ / H", button)) ApplyAndPlay();
            if (GUILayout.Button(AllBoats ? "ЦЕЛЬ: ВСЕ ЛОДКИ  →  только моя" : "ЦЕЛЬ: МОЯ ЛОДКА  →  все лодки", button)) AllBoats = !AllBoats;
            GUILayout.Space(8);
            GUILayout.Label("01 / ДВИГАТЕЛЬ", heading);
            Power = Slider("Сила газа", Power, 1, 20, "×");
            Speed = Slider("Лимит скорости", Speed, 1, 5, "×");
            Spin = Slider("Вращение (камера!)", Spin, -180, 180, " °/с");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Infinite ? "[●] Бесконечный газ" : "[ ] Бесконечный газ", button)) Infinite = !Infinite;
            if (GUILayout.Button(Instant ? "[●] Быстрый разгон" : "[ ] Быстрый разгон", button)) Instant = !Instant;
            GUILayout.EndHorizontal();
            if (GUILayout.Button(Shield ? "[●] Защита от гибели" : "[ ] Защита от гибели", button)) Shield = !Shield;
            GUILayout.Space(8);
            GUILayout.Label("02 / ХАОС И УПРАВЛЕНИЕ", heading);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("ИМПУЛЬС ВПЕРЁД [F6 / Num8]", button)) Impulse(0, 1, "Импульс вперёд");
            if (GUILayout.Button("ПОДПРЫГНУТЬ [Num5]", button)) Hop();
            if (GUILayout.Button("ТОРМОЗ [F7]", button)) Brake();
            GUILayout.EndHorizontal();
            GUILayout.Label("Импульсы относительно лодки: Num8 вперёд · Num2 назад · Num4/6 влево/вправо · Num7/9/1/3 по диагонали", small);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("← Num4", button)) Impulse(-1, 0, "Импульс влево");
            if (GUILayout.Button("↑ Num8", button)) Impulse(0, 1, "Импульс вперёд");
            if (GUILayout.Button("↓ Num2", button)) Impulse(0, -1, "Импульс назад");
            if (GUILayout.Button("→ Num6", button)) Impulse(1, 0, "Импульс вправо");
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("РАЗВОРОТ 180°", button)) Action("Разворот", b => b.Teleport(b.Rigidbody.position, Quaternion.AngleAxis(180, Vector3.up) * b.Rigidbody.rotation));
            if (GUILayout.Button("ВЫРОВНЯТЬ", button)) Action("Выравнивание", b => { b.Teleport(b.Rigidbody.position + Vector3.up * .5f, Quaternion.Euler(0, b.Rigidbody.rotation.eulerAngles.y, 0)); b.Rigidbody.angularVelocity = Vector3.zero; });
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("СОХРАНИТЬ ПОЗИЦИЮ", button)) Action("Позиция сохранена", b => anchors[b] = new Pose(b.Rigidbody.position, b.Rigidbody.rotation));
            if (GUILayout.Button("ВЕРНУТЬСЯ", button)) Action("Возврат", b => { if (anchors.TryGetValue(b, out var pose)) { b.Teleport(pose.position, pose.rotation); b.Rigidbody.linearVelocity = Vector3.zero; b.Rigidbody.angularVelocity = Vector3.zero; } });
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("TURBO", button)) { Infinite = Instant = true; Power = 5; Speed = 2; Spin = 0; Say("TURBO выбран. F8 — применить и играть."); }
            if (GUILayout.Button("БЕЗУМИЕ", button)) { Infinite = Instant = Shield = true; Power = 12; Speed = 3; Spin = 0; Say("БЕЗУМИЕ выбрано. F8 — применить. Вращение отдельно."); }
            GUI.enabled = true;
            if (GUILayout.Button("СБРОС [F10]", button)) Reset();
            GUILayout.EndHorizontal();
            var localBoat = LocalBoat();
            float speed = localBoat != null && localBoat.Rigidbody != null ? localBoat.Rigidbody.linearVelocity.magnitude : 0;
            GUILayout.Label($"ЛОДКА {(localBoat != null ? localBoat.BoatIndex : -1)} · {speed:F1} м/с · TICK {tickCount} · GAS {thrustCount}", heading);
            GUILayout.Label(Time.unscaledTime - lastThrustTime < 3 ? $"Тяга: {lastBaseForce:F0} + {lastBoostForce:F0} (фактический буст)" : "Газ работает после закрытия панели: удерживай ЛКМ или H.", small);
            GUILayout.Label("Изменения вступают в силу по F8. Вращение общей лодки видно всем.", small);
            GUILayout.Label(notice, small);
            GUILayout.EndArea();
            GUI.DragWindow(new Rect(0, 0, window.width, 65));
        }

        private float Slider(string text, float value, float min, float max, string unit)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(text, label, GUILayout.Width(185));
            value = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(230));
            GUILayout.Label(value.ToString("F1") + unit, small, GUILayout.Width(100));
            GUILayout.EndHorizontal();
            return value;
        }

        private void OnDestroy()
        {
            RestoreAngularLimits(true); SetVisible(false); harmony?.UnpatchSelf(); Instance = null;
            if (background != null) Destroy(background);
            if (tile != null) Destroy(tile);
            if (font != null) Destroy(font);
        }
    }

    [HarmonyPatch(typeof(BoatPhysicsController), "TimeManager_OnTick")]
    internal static class PhysicsTickPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            var original = AccessTools.Method(typeof(Rigidbody), nameof(Rigidbody.AddForceAtPosition), new[] { typeof(Vector3), typeof(Vector3), typeof(ForceMode) });
            int count = 0;
            foreach (var instruction in list)
                if (instruction.Calls(original)) { instruction.opcode = OpCodes.Call; instruction.operand = AccessTools.Method(typeof(Plugin), nameof(Plugin.Thrust)); count++; }
            if (count != 2) throw new InvalidOperationException("Unsupported game build: expected 2 thrust calls, found " + count);
            return list;
        }
        private static void Postfix(BoatPhysicsController __instance) => Plugin.Tick(__instance);
    }

    [HarmonyPatch(typeof(BoatPhysicsController), "SoftClampSpeed")]
    internal static class SpeedPatch
    {
        private static void Prefix(BoatPhysicsController __instance, ref float maxSpeed)
        {
            if (Plugin.Selected(__instance.GetComponent<NetworkBoat>())) maxSpeed *= Plugin.Instance.Applied.Speed;
        }
    }

    [HarmonyPatch(typeof(PirateGas), nameof(PirateGas.GasRampFactor))]
    internal static class InstantPatch
    {
        private static void Prefix(PirateGas __instance, ref float rampSeconds)
        {
            if (Plugin.Selected(__instance) && Plugin.Instance.Applied.Instant) rampSeconds = .001f;
        }
    }

    [HarmonyPatch(typeof(PirateGas), nameof(PirateGas.ConsumeGas))]
    internal static class FuelPatch
    {
        private static bool Prefix(PirateGas __instance) => !(Plugin.Selected(__instance) && Plugin.Instance.Applied.Infinite);
    }

    [HarmonyPatch(typeof(NetworkBoat), nameof(NetworkBoat.RespawnAt))]
    internal static class ShieldPatch
    {
        private static bool Prefix(NetworkBoat __instance, DeathCause cause) => !(cause != DeathCause.None && Plugin.Selected(__instance) && Plugin.Instance.Applied.Shield);
    }

    [HarmonyPatch(typeof(NetworkBoat), "ApplyRotationLocks")]
    internal static class RotationPatch
    {
        private static bool Prefix(NetworkBoat __instance, RaceState race, RigidbodyConstraints ____baseConstraints)
        {
            if (!Plugin.Selected(__instance) || race == null || __instance.Rigidbody == null ||
                (Mathf.Abs(Plugin.Instance.Applied.Spin) < .01f && !KeyboardTurning())) return true;
            var constraints = ____baseConstraints & ~RigidbodyConstraints.FreezeRotation;
            if (race.LockRotX) constraints |= RigidbodyConstraints.FreezeRotationX;
            __instance.Rigidbody.constraints = constraints;
            return false;
        }
        private static bool KeyboardTurning() => !Plugin.Instance.Visible && Keyboard.current != null &&
            (Keyboard.current.jKey.isPressed || Keyboard.current.lKey.isPressed);
    }

    [HarmonyPatch(typeof(PiratePlayer), "BuildOwnerInput")]
    internal static class MenuInputPatch
    {
        private static void Postfix(PiratePlayer __instance, ref PirateInput __result)
        {
            if (Plugin.Instance == null || !__instance.IsOwner) return;
            if (Plugin.Instance.Visible)
            {
                __result.CircularMovement = 0; __result.NormalGas = __result.MousePuff = __result.SwitchBoat = __result.UseItem = false;
            }
            else if (Plugin.Live && (Plugin.Instance.SmokeGasHeld || (Keyboard.current != null && Keyboard.current.hKey.isPressed)))
            { __result.NormalGas = true; __result.MousePuff = true; }
        }
    }

    [HarmonyPatch(typeof(BoatCameraRig), "ReadCameraInput")]
    internal static class CameraMenuPatch
    {
        private static bool Prefix()
        {
            if (Plugin.Instance == null || !Plugin.Instance.Visible) return true;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true; return false;
        }
    }

    [HarmonyPatch(typeof(BoatCameraRig), "ApplyCursorLock")]
    internal static class CursorLockPatch
    {
        private static void Prefix(ref bool locked) { if (Plugin.Instance != null && Plugin.Instance.Visible) locked = false; }
    }

    [HarmonyPatch(typeof(PlayerInputSystem), "get_InputBlocked")]
    internal static class InputBlockedPatch
    {
        private static void Postfix(ref bool __result) { if (Plugin.Instance != null && Plugin.Instance.Visible) __result = true; }
    }

    [HarmonyPatch(typeof(PlayerInputSystem), nameof(PlayerInputSystem.RefreshCursorVisibility))]
    internal static class CursorVisibilityPatch
    {
        private static void Postfix() { if (Plugin.Instance != null && Plugin.Instance.Visible) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; } }
    }
}
