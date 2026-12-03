using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using AlienDefenseClean.Core.Configuration;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace AlienDefenseClean.Levels.V0400
{
    public sealed class AlienDefenseLevel01DirectorV0400 : MonoBehaviour
    {
        public AlienDefenseLevel01StationV0400[] stations;
        public string nextSceneName = "Level02_Traversal";
        public int nextLevelId = 2;

        private AlienDefenseDevelopmentConfig configuration;
        private bool configurationReady;
        private bool configurationFailed;
        private bool previousHudEnabled;
        private Level01Settings Settings => configuration.level01;

        private Transform player;
        private int current;
        private bool briefing = true;
        private bool mainMenuVisible = true;
        private readonly AlienDefenseClean.Core.V0200.AlienDefenseMainMenu mainMenu =
            new AlienDefenseClean.Core.V0200.AlienDefenseMainMenu();
        private bool completed;
        private float savedTimeScale = 1f;
        private GUIStyle titleStyle, bodyStyle, buttonStyle, promptStyle, markerStyle;
        private Texture2D white;
        private AlienDefenseClean.Core.V0200.AlienDefenseHUDV0202 legacyHud;
        private readonly Dictionary<Light, float> mainLights = new Dictionary<Light, float>();
        private bool powerRestored;

        public bool IsCurrent(AlienDefenseLevel01StationV0400 station) =>
            configurationReady && !briefing && !completed && stations != null &&
            current >= 0 && current < stations.Length && stations[current] == station;

        private void Start()
        {
            white = Texture2D.whiteTexture;
            configuration = AlienDefenseDevelopmentConfig.Load();
            var errors = AlienDefenseLevel01Validation.Validate(this, configuration);
            if(errors.Count > 0)
            {
                configurationFailed = true;
                Debug.LogError("[LEVEL01 CONFIG] " + string.Join("\n", errors), this);
                Time.timeScale = 0f;
                return;
            }
            stations = stations.OrderBy(x => (int)x.kind).ToArray();
            foreach(var station in stations) station.Bind(this);
            configurationReady = true;
            FindPlayer();
            EnsurePlayerSafeSpawn();
            legacyHud = FindAnyObjectByType<AlienDefenseClean.Core.V0200.AlienDefenseHUDV0202>();
            if(legacyHud != null)
            {
                previousHudEnabled = legacyHud.enabled;
                legacyHud.enabled = false;
            }
            PreparePowerOutage();
            if (Time.timeScale > 0f) savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            white = Texture2D.whiteTexture;
        }

        private void Update()
        {
            if(!configurationReady || AlienDefenseClean.Core.V0300.AlienDefensePauseMenuV0300.IsOpen)return;
            if (briefing)
            {
                return;
            }

            if (completed)
            {
                return;
            }

            if (player == null) FindPlayer();
            AlienDefenseLevel01StationV0400 station = CurrentStation();
            if (station != null && station.CanInteract(player) && InteractionPressed()) station.Activate();
        }

        public void Complete(AlienDefenseLevel01StationV0400 station)
        {
            if (!IsCurrent(station)) return;
            if (station.kind == Level01SystemKind.Power) RestoreMainLights();
            AlienDefenseClean.Core.V0200.AlienDefenseCheckpointSystemV0200 checkpoint =
                AlienDefenseClean.Core.V0200.AlienDefenseCheckpointSystemV0200.Instance;
            if (checkpoint != null && player != null) checkpoint.SaveCheckpoint(player.position);

            current++;
            if (current >= stations.Length)
            {
                completed = true;
                var campaign = AlienDefenseClean.Core.V0200.AlienDefenseCampaignManagerV0200.Instance;
                if (campaign != null)
                    campaign.MarkLevelCompleted(1);
                try
                {
                    AlienDefenseClean.QA.AlienDefenseReportAPI.Event(
                        "CAMPAIGN",
                        "LEVEL_01_UNLOCKED_LEVEL_02",
                        "HighestUnlocked updated before transition"
                    );
                }
                catch { }
                Time.timeScale = 0f;
                return;
            }

            SetSharedObjective();
        }

        public bool CanActivate(AlienDefenseLevel01StationV0400 station) =>
            Time.timeScale > 0f && station != null && station.isActiveAndEnabled &&
            IsCurrent(station) && player != null &&
            Vector3.Distance(player.position, station.transform.position) <= station.interactionDistance;

        private void OnDestroy()
        {
            if(legacyHud != null && configurationReady) legacyHud.enabled = previousHudEnabled;
        }

        private void PreparePowerOutage()
        {
            foreach (Light sceneLight in FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (sceneLight == null || sceneLight.transform.IsChildOf(transform)) continue;
                mainLights[sceneLight] = sceneLight.intensity;
                sceneLight.enabled = false;
            }
        }

        private void RestoreMainLights()
        {
            powerRestored = true;
            foreach (var pair in mainLights)
            {
                if (pair.Key == null) continue;
                pair.Key.intensity = pair.Value;
                pair.Key.enabled = true;
            }
        }

        private void BeginMission()
        {
            if(!configurationReady || !briefing)return;
            briefing = false;
            Time.timeScale = savedTimeScale <= 0f ? 1f : savedTimeScale;
            SetSharedObjective();
        }

        private void SetSharedObjective()
        {
            var objectives = AlienDefenseClean.Core.V0200.AlienDefenseObjectiveSystemV0200.Instance;
            AlienDefenseLevel01StationV0400 station = CurrentStation();
            if (objectives != null && station != null)
                objectives.SetObjective(Settings.objectives[current].id, Settings.objectives[current].text, station.transform);
        }

        private void ContinueCampaign()
        {
            if(!configurationReady || !completed)return;
            Time.timeScale = savedTimeScale <= 0f ? 1f : savedTimeScale;
            var objectives = AlienDefenseClean.Core.V0200.AlienDefenseObjectiveSystemV0200.Instance;
            if (objectives != null && objectives.HasObjective) objectives.CompleteCurrent();
            var campaign = AlienDefenseClean.Core.V0200.AlienDefenseCampaignManagerV0200.Instance;
            if (campaign != null) campaign.LoadScene(nextSceneName, nextLevelId);
            else SceneManager.LoadScene(nextSceneName);
        }

        private AlienDefenseLevel01StationV0400 CurrentStation() =>
            stations != null && current >= 0 && current < stations.Length ? stations[current] : null;

        private void FindPlayer()
        {
            GameObject go = GameObject.Find("FirstPersonPlayer");
            if (go == null)
                go = FindObjectsByType<CharacterController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Select(x => x.gameObject).FirstOrDefault();
            if (go != null) player = go.transform;
        }

        private void EnsurePlayerSafeSpawn()
        {
            if(player==null)return;
            CharacterController cc=player.GetComponent<CharacterController>();
            if(cc==null)return;

            // Primero conserva la posición actual si ya existe suelo real.
            if(TryFindWalkableGround(player.position,out RaycastHit ground))
            {
                PlacePlayerOnGround(cc,ground.point);
                return;
            }

            // Si el punto de aparición está sobre un hueco, busca el suelo más
            // cercano en anillos; nunca deja al jugador en una coordenada inventada.
            Vector3 origin=player.position;
            Vector3[] directions={
                Vector3.zero,Vector3.forward,Vector3.back,Vector3.right,Vector3.left,
                (Vector3.forward+Vector3.right).normalized,
                (Vector3.forward-Vector3.right).normalized,
                (-Vector3.forward+Vector3.right).normalized,
                (-Vector3.forward-Vector3.right).normalized
            };
            for(int ring=1;ring<=8;ring++)
            {
                float radius=ring*2.25f;
                foreach(Vector3 direction in directions)
                {
                    if(direction==Vector3.zero&&ring>1)continue;
                    Vector3 probe=origin+direction*radius;
                    if(!TryFindWalkableGround(probe,out ground))continue;
                    PlacePlayerOnGround(cc,ground.point);
                    Debug.LogWarning("[LEVEL01 QA] Aparicion corregida: el punto inicial no tenia suelo. Nuevo suelo="+ground.point.ToString("F2"),this);
                    return;
                }
            }

            Debug.LogError("[LEVEL01 QA] No se encontro suelo transitable cerca del punto de aparicion. Revisar geometria de Level01_Awakening.",this);
        }

        private bool TryFindWalkableGround(Vector3 position,out RaycastHit selected)
        {
            selected=default;
            RaycastHit[] hits=Physics.RaycastAll(
                position+Vector3.up*18f,Vector3.down,45f,~0,
                QueryTriggerInteraction.Ignore);
            Array.Sort(hits,(x,y)=>x.distance.CompareTo(y.distance));
            foreach(RaycastHit hit in hits)
            {
                if(hit.collider==null||hit.collider.transform==player||
                   hit.collider.transform.IsChildOf(player))continue;
                if(hit.normal.y<.62f)continue;
                string n=hit.collider.name.ToLowerInvariant();
                if(n.Contains("trigger")||n.Contains("safety")||n.Contains("void"))continue;
                selected=hit;
                return true;
            }
            return false;
        }

        private static void PlacePlayerOnGround(CharacterController cc,Vector3 point)
        {
            bool wasEnabled=cc.enabled;
            cc.enabled=false;
            float feetOffset=Mathf.Max(.02f,cc.height*.5f-cc.center.y+cc.skinWidth);
            cc.transform.position=point+Vector3.up*feetOffset;
            cc.enabled=wasEnabled;
            Physics.SyncTransforms();
        }

        private bool InteractionPressed()
        {
            if(AlienDefenseClean.Core.V0300
                .AlienDefenseMobileControlsV0300
                .ConsumeInteractPressed())
                return true;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.E)) return true;
#endif
            if (!Application.isMobilePlatform || Input.touchCount == 0) return false;
            Rect button = MobileButtonRect();
            for (int i = 0; i < Input.touchCount; i++)
            {
                UnityEngine.Touch touch = Input.GetTouch(i);
                Vector2 guiPoint = new Vector2(touch.position.x, Screen.height - touch.position.y);
                if (touch.phase == UnityEngine.TouchPhase.Began && button.Contains(guiPoint)) return true;
            }
            return false;
        }

        private Rect MobileButtonRect()
        {
            float size = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) * .14f, 82f, 150f);
            return new Rect(Screen.width - size - 24f, Screen.height * .5f - size * .5f, size, size);
        }

        private void OnGUI()
        {
            var campaign = AlienDefenseClean.Core.V0200.AlienDefenseCampaignManagerV0200.Instance;
            if (campaign != null && campaign.IsLoading) return;
            EnsureStyles();
            if(configurationFailed)
            {
                GUI.Box(new Rect(20f, 20f, Mathf.Min(620f, Screen.width - 40f), 100f),
                    "No se pudo iniciar la misión. Vuelve al menú o reinicia el nivel.", bodyStyle);
                return;
            }
            if(!configurationReady)return;
            if (!powerRestored)
            {
                Color old = GUI.color;
                GUI.color = new Color(0f, .015f, .03f, .64f);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), white);
                GUI.color = old;
            }
            if (briefing)
            {
                DrawModal(Settings.title, Settings.briefing,
                    "COMENZAR");
                return;
            }
            if (completed)
            {
                DrawModal("SECTOR RESTAURADO", Settings.completion,
                    "SIGUIENTE NIVEL");
                return;
            }

            AlienDefenseLevel01StationV0400 station = CurrentStation();
            if (station == null) return;
            float distance = player == null ? 0f : Vector3.Distance(player.position, station.transform.position);
            DrawObjectivePanel(Settings.objectives[current].text, current + 1, stations.Length, distance);
            DrawWorldMarker(station.transform, distance);

            if (station.CanInteract(player))
            {
                GUI.Label(new Rect(Screen.width * .5f - 240f, Screen.height * .68f, 480f, 56f),
                    Application.isMobilePlatform ? "PULSA INTERACTUAR — " + station.actionText : "[ E ]  " + station.actionText,
                    promptStyle);
                if (Application.isMobilePlatform)
                {
                    Rect r = MobileButtonRect();
                    Color old = GUI.color; GUI.color = new Color(0f, .75f, 1f, .78f);
                    GUI.DrawTexture(r, white); GUI.color = old;
                    GUI.Label(r, "INTERACTUAR", buttonStyle);
                }
            }
        }

        private void DrawObjectivePanel(string text, int index, int total, float distance)
        {
            float width=Mathf.Min(540f,Screen.width-44f);
            Rect panel=new Rect(22f,22f,width,112f);
            Color old=GUI.color;
            GUI.color=new Color(.008f,.020f,.030f,.92f);
            GUI.DrawTexture(panel,white);
            GUI.color=new Color(.16f,.86f,.96f);
            GUI.DrawTexture(new Rect(panel.x,panel.y,3f,panel.height),white);
            GUI.color=old;
            GUI.Label(new Rect(panel.x+16f,panel.y+9f,panel.width-32f,25f),Settings.title,titleStyle);
            GUI.Label(new Rect(panel.x+16f,panel.y+38f,panel.width-32f,66f),
                $"OBJETIVO {index}/{total}: {text}\nDISTANCIA {distance:F1} m",bodyStyle);
        }

        private void DrawWorldMarker(Transform target, float distance)
        {
            Camera cam = Camera.main;
            if (cam == null || target == null) return;
            Vector3 screen = cam.WorldToScreenPoint(target.position + Vector3.up * 1.6f);
            if (screen.z <= 0f) return;
            float x = Mathf.Clamp(screen.x, 45f, Screen.width - 45f);
            float y = Mathf.Clamp(Screen.height - screen.y, 205f, Screen.height - 100f);
            GUI.Label(new Rect(x - 80f, y - 30f, 160f, 60f), "▼\n" + distance.ToString("F1") + " m", markerStyle);
        }

        private void DrawModal(string title, string text, string button)
        {
            if (briefing && mainMenuVisible)
            {
                if (mainMenu.Draw()) mainMenuVisible = false;
                return;
            }
            bool clicked = AlienDefenseClean.Core.V0200.AlienDefenseBriefingUIV0206.Draw(
                title, text, briefing ? "RESTAURA LOS SISTEMAS DE SOPORTE DE LA ESTACIÓN" : "MISIÓN COMPLETADA",
                button, new Color(.16f, .88f, 1f),
                briefing ? (System.Action)(() => mainMenuVisible = true) : null, true);
            if (clicked) { if (briefing) BeginMission(); else ContinueCampaign(); }
        }

        private void EnsureStyles()
        {
            if (titleStyle != null) return;
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
            titleStyle.normal.textColor = new Color(.16f, .88f, 1f);
            bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true };
            bodyStyle.normal.textColor = Color.white;
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            promptStyle = new GUIStyle(bodyStyle) { fontSize = 21, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            promptStyle.normal.textColor = new Color(.2f, 1f, 1f);
            markerStyle = new GUIStyle(promptStyle) { fontSize = 18 };
        }
    }

}

