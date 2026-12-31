using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace HitBoss.Multiplayer.Skate
{
    public sealed class SkateRaceResult
    {
        public string Name;
        public ulong PlayerId;
        public int Place, Kills, Coins;
        public double Seconds;
        public float Progress;
        public bool Finished, Disconnected;
    }

    // Presentation only. Race order, rewards and attack readiness come from the host.
    public sealed class SkateRaceFeedback : MonoBehaviour
    {
        [SerializeField] MatchHUD hud;
        SkateMatchRules rules;
        [SerializeField] Transform canvas;
        [SerializeField] TMP_Text banner, summary, leftResults, rightResults, countdown;
        [SerializeField] TMP_Text[] podium = new TMP_Text[3];
        [SerializeField] TMP_Text slide, item;
        [SerializeField] RectTransform slideCover;
        [SerializeField] UnityEngine.UI.Image itemIcon;
        public Sprite bombIcon, mineIcon;
        [Header("Editable scene UI")]
        public RectTransform boostMeter, boostFill;
        public TMP_Text boostLabel, killNotice;
        public UnityEngine.UI.Button leaveMatchButton;
        public bool SceneReady => artwork != null && boostFill != null && leaveMatchButton != null;
        readonly List<RectTransform> confetti = new List<RectTransform>();
        readonly List<Vector2> confettiSpeed = new List<Vector2>();
        SkateCombat local;
        int lastLap;
        bool finishShown;
        bool controlsVisible = true;
        float bannerUntil, confettiUntil;
        AudioSource audioSource;
        AudioClip finishSound;
        AudioClip killSound, fallSound;
        AudioSource feedbackAudio;
        [SerializeField] RaceHUDArtwork artwork;

        public void Bind(MatchHUD sceneHud, SkateMatchRules match)
        {
            hud=sceneHud;rules=match;canvas=transform;
            artwork.Bind(sceneHud,match);
            banner.gameObject.SetActive(false);
        }

        public void Initialize(MatchHUD sceneHud, SkateMatchRules match, Transform root)
        {
            hud = sceneHud; rules = match; canvas = root;
            if (hud.healthText == null) return;
            banner = Label("Race announcement", canvas, new Vector2(.2f,.73f), new Vector2(.8f,.83f), 30);
            banner.gameObject.SetActive(false);
            slide = Ability("SLIDE · LMB", 0, out slideCover);
            if (rules.uiTheme != null)
            {
                artwork=gameObject.AddComponent<RaceHUDArtwork>();
                artwork.Initialize(rules.uiTheme,hud,rules,canvas);
            }

            if (hud.endPanel == null || hud.resultText == null) return;
            if (artwork != null) return;
            var parent = hud.endPanel.transform;
            var background = hud.endPanel.GetComponent<UnityEngine.UI.Image>();
            if (background != null && rules.uiTheme == null) background.color = new Color(.025f,.045f,.09f,.96f);
            summary = Label("Personal race summary",parent,new Vector2(.025f,.72f),new Vector2(.975f,.82f),22);
            for (int place=1; place<=3; place++)
            {
                int column=place==1?1:place==2?0:2;
                float x=.08f+column*.285f;
                Color color=place==1?new Color(.38f,.27f,.06f,.98f):place==2?new Color(.19f,.24f,.31f,.98f):new Color(.31f,.16f,.09f,.98f);
                var panel=Panel("Podium "+place,parent,new Vector2(x,.55f),new Vector2(x+.265f,place==1?.72f:place==2?.69f:.66f),color);
                podium[place-1]=Label("Winner",panel,Vector2.zero,Vector2.one,22);
                if(rules.uiTheme!=null)
                {
                    RaceHUDArtwork.Skin(panel,rules.uiTheme.podiumBanners[place-1]);
                    RaceHUDArtwork.Picture("Medal",panel,rules.uiTheme.medals[place-1],new Vector2(.015f,.12f),new Vector2(.22f,.88f));
                    Anchor(podium[place-1].rectTransform,new Vector2(.23f,.04f),new Vector2(.97f,.96f));
                }
            }
            leftResults=Label("Results 1 to 10",parent,new Vector2(.025f,.18f),new Vector2(.49f,.54f),17);
            rightResults=Label("Results 11 to 20",parent,new Vector2(.51f,.18f),new Vector2(.975f,.54f),17);
            leftResults.alignment=rightResults.alignment=TextAlignmentOptions.TopLeft;
            countdown=Label("Return countdown",parent,new Vector2(.15f,.145f),new Vector2(.85f,.185f),15);
        }

        TMP_Text Ability(string title,int index,out RectTransform cover)
        {
            float x=.015f+index*.155f;
            var panel=Panel(title,canvas,new Vector2(x,.075f),new Vector2(x+.145f,.145f),new Color(.03f,.07f,.12f,.85f));
            if(rules.uiTheme!=null)RaceHUDArtwork.Skin(panel,rules.uiTheme.abilityPanel);
            cover=Panel("Cooldown",panel,Vector2.zero,Vector2.one,new Color(.2f,.47f,.58f,.55f));
            var label=Label("Label",panel,Vector2.zero,Vector2.one,15,title);
            return label;
        }

        TMP_Text Label(string name,Transform parent,Vector2 min,Vector2 max,float size,string text="")
        {
            TMP_Text template=hud.resultText!=null?hud.resultText:hud.healthText;
            var label=Instantiate(template,parent); label.name=name; label.gameObject.SetActive(true);
            label.text=text;label.richText=false;label.raycastTarget=false;label.color=Color.white;
            label.alignment=TextAlignmentOptions.Center;label.enableAutoSizing=true;
            label.fontSizeMin=10;label.fontSizeMax=size;label.textWrappingMode=TextWrappingModes.NoWrap;
            label.overflowMode=TextOverflowModes.Truncate;Anchor(label.rectTransform,min,max);
            label.rectTransform.offsetMin=new Vector2(6,2);label.rectTransform.offsetMax=new Vector2(-6,-2);
            return label;
        }

        static RectTransform Panel(string name,Transform parent,Vector2 min,Vector2 max,Color color)
        {
            var obj=new GameObject(name,typeof(RectTransform),typeof(UnityEngine.UI.Image));
            var image=obj.GetComponent<UnityEngine.UI.Image>();image.color=color;image.raycastTarget=false;
            image.transform.SetParent(parent,false);Anchor(image.rectTransform,min,max);return image.rectTransform;
        }
        static void Anchor(RectTransform rect,Vector2 min,Vector2 max)
        {rect.anchorMin=min;rect.anchorMax=max;rect.offsetMin=rect.offsetMax=Vector2.zero;rect.localScale=Vector3.one;}

        public void Notice(string text,Color color,float seconds)
        {
            if (banner==null) return;
            banner.text=text;banner.color=color;bannerUntil=Time.unscaledTime+seconds;banner.gameObject.SetActive(true);
            banner.GetComponent<HitBoss.UI.UIEntrance>()?.Replay();
        }
        public void ShowKillCombo(string title, int coins, int combo)
        {
            if (killNotice == null) return;
            killNotice.richText = true;
            killNotice.fontStyle = FontStyles.Bold;
            killNotice.text = title + "\n<size=55%>+" + coins + " COINS</size>";
            killNotice.color = combo >= 4 ? new Color(.3f, 1f, 1f) : combo == 3 ? new Color(1f, .4f, .8f) :
                combo == 2 ? new Color(1f, .65f, .15f) : new Color(1f, .9f, .25f);
            killNotice.gameObject.SetActive(true);
            killNotice.GetComponent<HitBoss.UI.UIEntrance>()?.Replay();
            PlayFeedback(true, combo);
        }
        public void ShowFall(byte kind)
        {
            Notice(kind == 1 ? "KNOCKED OUT!" : kind == 2 ? "FELL OFF!" : "KNOCKED DOWN!",
                new Color(1f, .65f, .25f), 1.5f);
            PlayFeedback(false, 0);
        }
        void PlayFeedback(bool kill, int combo)
        {
            if (feedbackAudio == null)
            {
                feedbackAudio = gameObject.AddComponent<AudioSource>();
                feedbackAudio.playOnAwake = false; feedbackAudio.spatialBlend = 0;
            }
            if (kill && killSound == null) killSound = MakeCue(true);
            if (!kill && fallSound == null) fallSound = MakeCue(false);
            feedbackAudio.pitch = kill ? 1f + Mathf.Min(5, combo - 1) * .09f : 1f;
            feedbackAudio.PlayOneShot(kill ? killSound : fallSound, .25f * PlayerPrefs.GetFloat("settings.effects", 1f));
        }
        static AudioClip MakeCue(bool kill)
        {
            const int rate = 22050;
            var samples = new float[(int)(rate * .24f)];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / rate, fade = Mathf.Clamp01(t / .008f) * Mathf.Exp(-t * 18);
                float phase = kill ? 440 * t + 850 * t * t : 220 * t - 230 * t * t;
                samples[i] = (Mathf.Sin(phase * Mathf.PI * 2) + Mathf.Sin(phase * Mathf.PI * 3) * .25f) * fade * .5f;
            }
            var clip = AudioClip.Create(kill ? "Kill combo chime" : "Knockdown cue", samples.Length, 1, rate, false);
            clip.SetData(samples, 0); return clip;
        }
        public void UpdateRace(SkateCombat player)
        {
            local=player;
            int lap=player.CompletedLaps.Value;
            if (lap>lastLap && !player.HasFinishedRace && !player.Finished.Value)
                Notice(lap==rules.RequiredLaps-1?"FINAL LAP!":"LAP "+(lap+1)+" / "+rules.RequiredLaps,new Color(.65f,1f,.3f),2.2f);
            lastLap=lap;
            if (SkateRoundSeries.Instance == null && !finishShown && player.HasFinishedRace)
            {
                finishShown=true;PlayFinishSound();
                if (player.FinishPlace.Value<=3) Celebrate();
            }
        }

        public void SetControlsVisible(bool visible,bool showItem)
        {
            if (slideCover == null) return;
            controlsVisible = visible;
            slideCover.parent.gameObject.SetActive(visible);
            if (!visible && banner != null) banner.gameObject.SetActive(false);
        }

        public void DrawResults(SkateCombat player,SkateRaceResult[] rows,int secondsToMenu)
        {
            if(artwork!=null){artwork.Results(player,rows,secondsToMenu);return;}
            if (hud.resultText==null || summary==null) return;
            var title=hud.resultText;
            Anchor(title.rectTransform,new Vector2(.025f,.82f),new Vector2(.975f,.98f));
            title.fontSizeMax=42;title.fontSizeMin=20;title.richText=false;
            title.text=player.HasFinishedRace?"CONGRATULATIONS!  YOU FINISHED "+Ordinal(player.FinishPlace.Value).ToUpperInvariant():"RACE COMPLETE · DID NOT FINISH";
            title.color=player.HasFinishedRace?new Color(1f,.87f,.35f):Color.white;
            summary.text=(player.HasFinishedRace?"TIME "+TimeLabel(player.FinishSeconds.Value)+"     ":"")+"KILLS "+player.Kills.Value+"     +"+player.CoinsEarned.Value+" COINS";
            for (int i=0;i<3;i++)
            {
                var winner=rows.FirstOrDefault(r=>r.Finished && r.Place==i+1);
                podium[i].text="#"+(i+1)+"\n"+(winner==null?(rules.Running?"Waiting…":"No finisher"):winner.Name+"\n"+TimeLabel(winner.Seconds));
            }
            string Row(SkateRaceResult row) => (row.Finished?row.Place.ToString("00"):"—")+"  "+row.Name+"  ·  "+(row.Finished?TimeLabel(row.Seconds):row.Disconnected?"LEFT":rules.Running?"RACING":"DNF")+"  ·  "+row.Kills+" K";
            leftResults.text=string.Join("\n",rows.Take(10).Select(Row));
            rightResults.text=string.Join("\n",rows.Skip(10).Take(10).Select(Row));
            countdown.text=secondsToMenu>=0?"MAIN MENU IN "+secondsToMenu+"s":"OTHER RACERS ARE STILL FINISHING";
        }
        public void DrawArtwork(SkateCombat player,bool results,bool paused) => artwork?.Draw(player,results,paused);
        public void ShowSeriesResults(SkateCombat local, SkateCombat[] sorted, SkateRoundSeries series, int place)
            => artwork?.SeriesResults(local, sorted, series, place);

        public void CelebrateResult()
        {
            Celebrate();
            PlayFinishSound();
        }
        public void SetRaceRound(bool isRace)
        {
            lastLap = 0;
            finishShown = false;
            if (banner != null) banner.gameObject.SetActive(false);
            if (killNotice != null) killNotice.gameObject.SetActive(false);
            artwork?.SetRaceRound(isRace);
        }
        public static string Ordinal(int place)
        {
            int tail=place%100;
            return place+(tail>=11 && tail<=13?"th":place%10==1?"st":place%10==2?"nd":place%10==3?"rd":"th");
        }
        public static string TimeLabel(double seconds)
        {
            int hundredths=Mathf.Max(0,(int)System.Math.Round(seconds*100));
            return (hundredths/6000).ToString("00")+":"+(hundredths/100%60).ToString("00")+"."+(hundredths%100).ToString("00");
        }

        void Update()
        {
            if (banner!=null && (Time.unscaledTime>=bannerUntil || !controlsVisible)) banner.gameObject.SetActive(false);
            if (local!=null && local.IsSpawned && slide!=null)
            {
                float slideWait=local.CooldownRemaining();
                slideCover.anchorMax=new Vector2(Mathf.Clamp01(local.CooldownFraction()),1);
                slide.text="SLIDE · LMB"+(slideWait>.01f?"  "+slideWait.ToString("F1")+"s":"  READY");
            }
            for (int i=confetti.Count-1;i>=0;i--)
            {
                var piece=confetti[i];
                if (Time.unscaledTime>=confettiUntil){Destroy(piece.gameObject);confetti.RemoveAt(i);confettiSpeed.RemoveAt(i);continue;}
                confettiSpeed[i]+=Vector2.down*95f*Time.unscaledDeltaTime;
                piece.anchoredPosition+=confettiSpeed[i]*Time.unscaledDeltaTime;
                piece.Rotate(0,0,(i%2==0?1:-1)*140f*Time.unscaledDeltaTime);
            }
        }
        void Celebrate()
        {
            confettiUntil=Time.unscaledTime+2.5f;
            var rect=(RectTransform)canvas;float width=rect.rect.width;
            for (int i=0;i<32;i++)
            {
                var piece=Panel("Finish confetti",canvas,new Vector2(.5f,.8f),new Vector2(.5f,.8f),Color.HSVToRGB((i*.137f)%1,.65f,1));
                piece.sizeDelta=new Vector2(7,14);piece.anchoredPosition=new Vector2((i%2==0?-1:1)*width*.32f,0);
                confetti.Add(piece);confettiSpeed.Add(new Vector2((i%2==0?1:-1)*Random.Range(50,180),Random.Range(60,180)));
            }
        }
        void PlayFinishSound()
        {
            if(audioSource==null)
            {
                audioSource=gameObject.AddComponent<AudioSource>();audioSource.spatialBlend=0;audioSource.volume=.18f;audioSource.playOnAwake=false;
            }
            if(finishSound!=null){audioSource.PlayOneShot(finishSound);return;}
            const int rate=22050;float[] samples=new float[rate];float[] notes={659.25f,830.61f,987.77f,1318.51f};
            for(int i=0;i<samples.Length;i++)
            {
                float t=(float)i/rate;int note=Mathf.Min(3,(int)(t/.22f));float phase=t-note*.22f;
                samples[i]=Mathf.Sin(t*notes[note]*Mathf.PI*2)*Mathf.Clamp01(phase/.015f)*Mathf.Exp(-phase*9f)*.5f;
            }
            finishSound=AudioClip.Create("Race finish chime",samples.Length,1,rate,false);finishSound.SetData(samples,0);audioSource.PlayOneShot(finishSound);
        }
        static Sprite Icon(int kind)
        {
            var texture=new Texture2D(48,48,TextureFormat.RGBA32,false){name="Race item icon",filterMode=FilterMode.Bilinear};
            var pixels=new Color[48*48];
            for(int y=0;y<48;y++) for(int x=0;x<48;x++)
            {
                bool body=kind==0?(x-23)*(x-23)+(y-21)*(y-21)<225:kind==1?((x-24)*(x-24)/1.8f+(y-19)*(y-19)*2)<260:Mathf.Abs(x-24)+Mathf.Abs(y-24)<16;
                bool fuse=kind==0&&x>=29&&x<=33&&y>=31&&y<=41;
                bool light=kind==1&&(x-24)*(x-24)+(y-27)*(y-27)<25;
                pixels[y*48+x]=light?new Color(1,.25f,.1f):fuse?new Color(1,.75f,.2f):body?new Color(.7f,.88f,1):Color.clear;
            }
            texture.SetPixels(pixels);texture.Apply();return Sprite.Create(texture,new Rect(0,0,48,48),new Vector2(.5f,.5f));
        }
        void OnDestroy()
        {
            if(finishSound!=null)Destroy(finishSound);
            if(killSound!=null)Destroy(killSound);
            if(fallSound!=null)Destroy(fallSound);
        }
    }
}
