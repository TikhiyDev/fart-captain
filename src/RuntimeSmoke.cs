using System;
using System.Collections;
using HarmonyLib;
using PuffPirates.CameraRig;
using PuffPirates.Systems;
using PuffPirates.Players;
using PuffPirates.Networking;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FartCaptain
{
    // Explicit developer-only command-line test. No lobby, network connection or input automation.
    internal static class RuntimeSmoke
    {
        internal static IEnumerator Run(Plugin plugin)
        {
            yield return null;
            System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FartCaptain-runtime-selftest.txt"), "SELFTEST BEGIN " + DateTime.UtcNow.ToString("o") + Environment.NewLine);
            bool success = false;
            GameObject cameraObject = null, bodyObject = null;
            var previousCamera = BoatCameraRig.Active;
            Scene scene = default;
            try
            {
                void Check(bool value, string message)
                {
                    if (!value) throw new InvalidOperationException(message);
                    plugin.SmokeLog("SELFTEST PASS " + message);
                }
                cameraObject = new GameObject("FartCaptain smoke camera");
                cameraObject.AddComponent<CinemachineCamera>();
                cameraObject.AddComponent<CinemachineFollow>();
                var rig = cameraObject.AddComponent<BoatCameraRig>();
                plugin.Visible = true;
                AccessTools.Method(typeof(BoatCameraRig), "ApplyCursorLock").Invoke(rig, new object[] { true });
                Check((int)AccessTools.Field(typeof(BoatCameraRig), "_cursorLocked").GetValue(rig) == 0, "patched camera refuses cursor capture while menu is open");
                AccessTools.Field(typeof(BoatCameraRig), "_yaw").SetValue(rig, 33f);
                AccessTools.Method(typeof(BoatCameraRig), "ReadCameraInput").Invoke(rig, null);
                Check((float)AccessTools.Field(typeof(BoatCameraRig), "_yaw").GetValue(rig) == 33f, "menu camera input leaves yaw unchanged");
                var input = new PlayerInputSystem(null, null);
                input.InputBlocked = false;
                Check(input.InputBlocked, "menu blocks gameplay through original input system");
                input.RefreshCursorVisibility();
                Check(Cursor.visible && Cursor.lockState == CursorLockMode.None, "cursor stays visible and unlocked after original visibility handler");
                plugin.Visible = false;
                Check(!input.InputBlocked, "closing menu restores original gameplay input state");
                Check(!Plugin.Host && !Plugin.Live, "menu tests do not start a host or arm controls");

                scene = SceneManager.CreateScene("FartCaptainPhysicsSmoke", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                bodyObject = new GameObject("FartCaptain smoke body");
                SceneManager.MoveGameObjectToScene(bodyObject, scene);
                var body = bodyObject.AddComponent<Rigidbody>();
                body.useGravity = false; body.mass = 60; body.linearDamping = 0; body.angularDamping = 0;
                bodyObject.AddComponent<BoxCollider>();
                float extra = Plugin.ApplyBoost(body, Vector3.forward * 900, 20, ForceMode.Impulse);
                scene.GetPhysicsScene().Simulate(.02f);
                Check(Mathf.Abs(extra - 480) < .001f && Mathf.Abs(body.linearVelocity.z - 8) < .01f, "actual Unity impulse produces capped 8 m/s boost");
                Check(body.angularVelocity.magnitude < .001f, "centre-of-mass boost adds no passenger-camera rotation");
                body.linearVelocity = Vector3.zero;
                Plugin.ApplyBoost(body, Vector3.forward * 235, 5, ForceMode.Force);
                scene.GetPhysicsScene().Simulate(.02f);
                Check(Mathf.Abs(body.linearVelocity.z - 940f / 60f * .02f) < .01f, "actual Unity sustained thrust matches requested 5x boost");
                success = true;
            }
            catch (Exception error) { plugin.SmokeLog("SELFTEST FAILED " + error); }
            finally
            {
                plugin.Visible = false;
                if (cameraObject != null) UnityEngine.Object.Destroy(cameraObject);
                if (bodyObject != null) UnityEngine.Object.Destroy(bodyObject);
                BoatCameraRig.Active = previousCamera;
                if (scene.IsValid()) SceneManager.UnloadSceneAsync(scene);
            }
            yield return null;
            if (success && Array.IndexOf(Environment.GetCommandLineArgs(), "-fartcaptain-host-selftest") >= 0)
            {
                var hostTest = RunHost(plugin);
                while (true)
                {
                    bool next;
                    try { next = hostTest.MoveNext(); }
                    catch (Exception error) { plugin.SmokeLog("SELFTEST HOST FAILED " + error); success = false; break; }
                    if (!next) break;
                    yield return hostTest.Current;
                }
                plugin.SmokeGasHeld = false;
                plugin.Reset();
                var connection = UnityEngine.Object.FindAnyObjectByType<ConnectionSystem>();
                if (connection != null) connection.Leave();
                yield return new WaitForSecondsRealtime(2);
            }
            plugin.SmokeLog(success ? "SELFTEST COMPLETE PASS" : "SELFTEST COMPLETE FAIL");
            Application.Quit(success ? 0 : 1);
        }

        private static IEnumerator RunHost(Plugin plugin)
        {
            void Check(bool value, string message)
            {
                if (!value) throw new InvalidOperationException(message);
                plugin.SmokeLog("SELFTEST HOST PASS " + message);
            }
            yield return new WaitForSecondsRealtime(3);
            var connection = UnityEngine.Object.FindAnyObjectByType<ConnectionSystem>();
            Check(connection != null, "official connection system found");
            connection.StartSolo();
            float deadline = Time.realtimeSinceStartup + 25;
            while ((RaceState.Instance == null || PiratePlayer.Local == null || !Plugin.Host) && Time.realtimeSinceStartup < deadline) yield return null;
            Check(Plugin.Host && PiratePlayer.Local != null && RaceState.Instance != null, "official solo starts a real FishNet host with owned player");
            deadline = Time.realtimeSinceStartup + 15;
            while (!SceneManager.GetSceneByName("LobbyScene").isLoaded && Time.realtimeSinceStartup < deadline) yield return null;
            yield return new WaitForSecondsRealtime(1);
            plugin.Infinite = plugin.Instant = plugin.Shield = true; plugin.Power = 5; plugin.Speed = 2;
            plugin.SmokeApply();
            PiratePlayer.Local.HostSetReady(true);
            var launcher = UnityEngine.Object.FindAnyObjectByType<RaceLauncherSystem>();
            Check(launcher != null, "official race launcher found");
            var lobby = (LobbySystem)AccessTools.Field(typeof(RaceLauncherSystem), "_lobby").GetValue(launcher);
            deadline = Time.realtimeSinceStartup + 5;
            while (!lobby.CanStart && Time.realtimeSinceStartup < deadline) yield return null;
            Check(lobby.CanStart, "lobby ready cache updated before official race start");
            launcher.BeginRace();
            deadline = Time.realtimeSinceStartup + 35;
            while ((Plugin.LocalBoat() == null || RaceState.Instance == null || !RaceState.Instance.CanMove) && Time.realtimeSinceStartup < deadline) yield return null;
            var boat = Plugin.LocalBoat();
            Check(boat != null && RaceState.Instance != null && RaceState.Instance.CanMove, "official solo race spawned a moving local boat");
            Check(Plugin.Live && Plugin.Selected(boat) && plugin.Applied.Infinite, "applied settings and target survive lobby-to-race transition");
            var gas = PiratePlayer.Local.Gas;
            gas._svGasEnergy.Value = 15; gas._svGasDepleted.Value = false;
            gas.ConsumeGas(3);
            Check(Mathf.Abs(gas.GasEnergy - 15) < .01f, "actual patched ConsumeGas stops fuel consumption on host");
            plugin.SmokeGasHeld = true;
            long before = plugin.SmokeThrustCount;
            yield return new WaitForSecondsRealtime(2);
            Check(plugin.SmokeThrustCount > before && plugin.SmokeBoostForce > 0, "real host tick and replicated input call boosted thrust patch");
            Check(Mathf.Abs(gas.GasEnergy - gas.MaxGas) < .01f && !gas.GasDepleted, "infinite gas replenishes actual server fuel while thrusting");
            Check(boat.Rigidbody.linearVelocity.magnitude > .1f, "boosted host boat physically moves");
            plugin.SmokeGasHeld = false;
        }
    }
}
