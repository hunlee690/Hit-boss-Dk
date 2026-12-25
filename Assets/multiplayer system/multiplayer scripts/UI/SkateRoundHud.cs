using System.Linq;
using HitBoss.Multiplayer.Skate;
using HitBoss.UI;
using TMPro;
using UnityEngine;

namespace HitBoss.Multiplayer
{
    internal sealed class SkateRoundHud : MonoBehaviour
    {
        SkateRoundSeries series;
        SkateMatchRules race;
        PauseMenu pause;
        RectTransform root, intro, status;
        TMP_Text header, announcement, modeName;
        UnityEngine.UI.Image countdown;
        RoundPhase lastResultsPhase;
        int lastRound;
        float refreshAt;

        public void Bind(SkateRoundSeries value, SkateMatchRules rules)
        {
            series = value;
            race = rules;
            var template = race.SceneHud != null ? race.SceneHud.timerText : null;
            if (template == null) return;
            pause = FindFirstObjectByType<PauseMenu>(FindObjectsInactive.Include);
            root = CreateRect("Round HUD", template.transform.parent, Vector2.zero, Vector2.one);
            var theme = race.uiTheme;
            status = Plate(root, "Round status", new Vector2(.365f, .895f), new Vector2(.635f, .966f), theme?.abilityPanel);
            header = Label(template, status, "Round information", new Vector2(.07f,.15f), new Vector2(.93f,.85f), 24);
            intro = Plate(root, "Round announcement", new Vector2(.31f,.815f), new Vector2(.69f,.98f), theme?.titleBanner);
            intro.gameObject.SetActive(false);
            intro.gameObject.AddComponent<UIEntrance>();
            announcement = Label(template, intro, "Round number", new Vector2(.14f,.48f), new Vector2(.86f,.91f), 49);
            announcement.color = new Color(1,.85f,.25f);
            modeName = Label(template, intro, "Round mode", new Vector2(.14f,.15f), new Vector2(.86f,.48f), 27);
            countdown = RaceHUDArtwork.Picture("Countdown", root, null, new Vector2(.45f,.06f), new Vector2(.55f,.215f));
            countdown.preserveAspect = true;
            countdown.enabled = false;
        }

        void Update()
        {
            if (root == null || !series.IsSpawned || series.Round.Value == 0 || Time.unscaledTime < refreshAt) return;
            refreshAt = Time.unscaledTime + .1f;
            bool visible = pause == null || !pause.IsPaused;
            root.gameObject.SetActive(visible);
            var panel = race.SceneHud.endPanel;
            if (!visible)
            {
                if (panel != null) panel.SetActive(false);
                return;
            }
            var players = SkateCombat.Players.Where(p => p != null && p.IsSpawned).ToArray();
            var local = players.FirstOrDefault(p => p.IsOwner && !p.Player.IsBot.Value);
            if (local == null) return;
            bool results = series.ShowResultsPanel;
            if (panel != null && panel.activeSelf != results) panel.SetActive(results);
            int seconds = Mathf.Max(0, Mathf.CeilToInt((float)(series.EndsAt.Value - series.Now)));
            string name = RoundArena.Title(series.Mode.Value);
            if (results)
            {
                intro.gameObject.SetActive(false);
                status.gameObject.SetActive(false);
                countdown.enabled = false;
                bool final = series.Phase.Value == RoundPhase.Complete;
                var order = final
                    ? players.OrderByDescending(p => p.SeriesPoints.Value).ThenByDescending(p => p.RoundWins.Value)
                    : players.OrderBy(p => p.RoundPlacement.Value == 0 ? int.MaxValue : p.RoundPlacement.Value)
                        .ThenByDescending(p => p.SeriesPoints.Value);
                var rows = order.ToArray();
                int place = final ? RaceHUDArtwork.FinalPlace(rows, local) : local.RoundPlacement.Value;
                race.RoundFeedback?.ShowSeriesResults(local, rows, series, place);
                if (lastResultsPhase != series.Phase.Value)
                {
                    if (panel != null)
                        foreach (var animation in panel.GetComponentsInChildren<UIEntrance>())
                            animation.Replay();
                    bool footballWin = series.BlueGoals.Value != series.OrangeGoals.Value && place == 1;
                    bool celebrate = final ? place == 1 : series.Mode.Value == RoundMode.SkateFootball
                        ? footballWin : place > 0 && place <= 3;
                    if (celebrate) race.RoundFeedback?.CelebrateResult();
                    lastResultsPhase = series.Phase.Value;
                }
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            lastResultsPhase = RoundPhase.Playing;
            if (lastRound != series.Round.Value)
            {
                if (local.Player.playerCamera != null && !Application.isMobilePlatform)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                lastRound = series.Round.Value;
            }
            double untilGo = series.GoAt.Value - series.Now;
            bool staging = series.Phase.Value == RoundPhase.Intro;
            bool reveal = series.Phase.Value == RoundPhase.Results;
            bool announce = staging || reveal;
            intro.gameObject.SetActive(announce);
            bool go = !announce && untilGo > -.65;
            status.gameObject.SetActive(!announce && !go && !series.IsRace);
            countdown.enabled = false;
            if (reveal)
            {
                announcement.text = "ROUND " + series.Round.Value + " COMPLETE";
                modeName.text = series.PodiumTime >= SkateRoundSeries.PodiumRevealDelay
                    ? "#" + Mathf.Max(1, local.RoundPlacement.Value) + "   •   +" + local.LastRoundPoints.Value + " POINTS"
                    : name.ToUpperInvariant();
                return;
            }
            if (staging || go)
            {
                announcement.text = "ROUND " + series.Round.Value;
                modeName.text = name.ToUpperInvariant();
                var theme = race.uiTheme;
                if (theme != null && (!staging || untilGo <= 3.0))
                {
                    int digit = Mathf.Clamp(Mathf.CeilToInt((float)untilGo), 1, 3);
                    countdown.sprite = untilGo > 0 ? theme.digits[digit] : theme.go;
                    countdown.enabled = countdown.sprite != null;
                }
                return;
            }
            string detail = "";
            if (series.Mode.Value == RoundMode.SkateFootball)
            {
                bool blue = local.RoundTeam.Value == 0;
                detail = (blue ? "BLUE " + series.BlueGoals.Value + " – " + series.OrangeGoals.Value :
                    "ORANGE " + series.OrangeGoals.Value + " – " + series.BlueGoals.Value) + " · " + seconds + "s";
            }
            else if (series.Mode.Value == RoundMode.ArenaBattle || series.Mode.Value == RoundMode.TrailSurvival)
            {
                detail = local.RoundKills + " KNOCKOUTS   •   " + seconds + "s";
                if (series.Mode.Value == RoundMode.TrailSurvival)
                {
                    if (local.Downed.Value) detail = "RESPAWNING · " + seconds + "s";
                    else if (local.IsProtected) detail = "SAFE " +
                        Mathf.CeilToInt((float)(local.ProtectedUntil.Value - series.Now)) + "s · " + seconds + "s LEFT";
                }
            }
            else if (series.Walking)
                detail = (local.HasFinishedRace ? "#" + local.FinishPlace.Value + " OUT · " :
                    players.Count(p => !p.HasFinishedRace) + " LEFT · ") + seconds + "s";
            header.text = detail;
        }

        static RectTransform Plate(Transform parent, string name, Vector2 min, Vector2 max, Sprite background)
        {
            var image = RaceHUDArtwork.Picture(name, parent, background, min, max);
            image.preserveAspect = false;
            RaceHUDArtwork.Skin(image.transform, background);
            if (background == null) image.color = new Color(.025f,.05f,.14f,.9f);
            return image.rectTransform;
        }
        static RectTransform CreateRect(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = min; rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }
        static TMP_Text Label(TMP_Text template, Transform parent, string name, Vector2 min, Vector2 max, int size)
        {
            var rect = CreateRect(name, parent, min, max);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = template.font;
            label.fontSharedMaterial = template.fontSharedMaterial;
            label.enableAutoSizing = true;
            label.fontSizeMin = size / 2; label.fontSizeMax = size; label.fontSize = size;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.fontStyle = FontStyles.Bold;
            label.richText = false;
            label.raycastTarget = false;
            label.color = Color.white;
            return label;
        }
        void OnDestroy() { if (root != null) Destroy(root.gameObject); }
    }
}
