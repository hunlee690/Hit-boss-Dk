using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
namespace HitBoss.Multiplayer.Skate
{
    public sealed class MobileRaceControls : MonoBehaviour
    {
        public GameObject controlsRoot, actionsRoot;
        public UnityEngine.UI.Image itemImage;
        public TMPro.TMP_Text itemCount, itemName;
        public Sprite bomb, mine, spikes, fireball, shield, empty;
        public UnityEngine.UI.Image aimReticle;
        public TMPro.TMP_Text aimTargetName;
        public bool previewInEditor=true;
        public static MobileRaceControls Instance {get;private set;}
        public static bool Left,Right,Brake,Boost;
        public static Vector2 WalkingStick { get; internal set; }
        static bool jump;
        static Vector2 look;
        public static float Steering => (Right?1:0)-(Left?1:0);
        public static bool TakeJump(){bool value=jump;jump=false;return value;}
        public static Vector2 TakeLook(){var value=look;look=Vector2.zero;return value;}
        SkateCombat local;
        MobileRaceButton[] buttons;
        MobileWalkingJoystick joystick;
        void Awake()
        {
            Instance=this;
            ResetInput();
            joystick = actionsRoot.GetComponentInChildren<MobileWalkingJoystick>(true);
            buttons=actionsRoot.GetComponentsInChildren<MobileRaceButton>(true);
        }
        void Update()
        {
            local=SkateCombat.Players.FirstOrDefault(p=>p!=null&&p.IsSpawned&&p.IsOwner&&!p.Player.IsBot.Value);
            bool visible=(Application.isMobilePlatform||Touchscreen.current!=null||Application.isEditor&&previewInEditor)&&local!=null&&!local.Finished.Value;
            controlsRoot.SetActive(visible);
            if(visible){Cursor.lockState=CursorLockMode.None;Cursor.visible=true;}
            var series = SkateRoundSeries.Instance;
            bool enabled=visible&&local.CanAct&&!local.Player.IsPaused&&series?.OnPodium!=true;
            actionsRoot.SetActive(enabled);
            bool walking = series != null && series.Walking;
            bool trail = series != null && series.Mode.Value == RoundMode.TrailSurvival;
            if (joystick != null && joystick.gameObject.activeSelf != walking) joystick.gameObject.SetActive(walking);
            foreach (var button in buttons)
            {
                var action = button.action;
                bool steer = action == MobileRaceButton.Action.Left || action == MobileRaceButton.Action.Right;
                bool show = action != MobileRaceButton.Action.Forward;
                if (walking) show = action == MobileRaceButton.Action.WalkingJump;
                else if (trail) show = steer || action == MobileRaceButton.Action.Brake;
                else if (action == MobileRaceButton.Action.WalkingJump) show = false;
                else if (series != null && (action == MobileRaceButton.Action.Item || action == MobileRaceButton.Action.Boost))
                    show = series.HasCombat;
                if (button.gameObject.activeSelf != show) button.gameObject.SetActive(show);
            }
            if(!enabled)ResetInput();
            if(local!=null)
            {
                bool hasItem=local.ItemCount.Value>0;
                Sprite icon=local.Item.Value==(int)SkateWeapon.Bomb?bomb:local.Item.Value==(int)SkateWeapon.Mine?mine:local.Item.Value==(int)SkateWeapon.Spikes?spikes:local.Item.Value==(int)SkateWeapon.Fireball?fireball:local.Item.Value==(int)SkateWeapon.Shield?shield:null;
                if(itemImage!=null)itemImage.sprite=hasItem&&icon!=null?icon:empty;
                if(itemName!=null){bool shieldTimer=!hasItem&&local.Shielded;itemName.text=shieldTimer?"SHIELD\n"+Mathf.CeilToInt(local.ShieldRemaining)+"s":hasItem&&icon==null?SkateCombat.ItemName(local.Item.Value):"";itemName.gameObject.SetActive(shieldTimer||hasItem&&icon==null);}
            }
            bool aiming=local!=null&&local.IsAimingWeapon;
            if(aimReticle!=null){aimReticle.gameObject.SetActive(aiming);aimReticle.color=local!=null&&local.AimTarget!=null?new Color(1f,.65f,.1f):Color.white;}
            if(aimTargetName!=null){aimTargetName.gameObject.SetActive(aiming);aimTargetName.text=aiming&&local.AimTarget!=null?local.AimTarget.Player.Username.Value.ToString():aiming?"HOLD TO AIM • RELEASE TO FIRE":"";}
            if(itemCount!=null&&local!=null)itemCount.text=local.ItemCount.Value>1?local.ItemCount.Value.ToString():"";
        }
        public void Press(MobileRaceButton.Action action,bool held)
        {
            switch(action){case MobileRaceButton.Action.Left:Left=held;break;case MobileRaceButton.Action.Right:Right=held;break;
            case MobileRaceButton.Action.Brake:Brake=held;break;case MobileRaceButton.Action.Boost:Boost=held;break;
            case MobileRaceButton.Action.Jump:
            case MobileRaceButton.Action.WalkingJump:if(held)jump=true;break;
            case MobileRaceButton.Action.Slide:if(held)local?.MobileSlide();break;
            case MobileRaceButton.Action.Item:local?.MobileItem(held);break;
            case MobileRaceButton.Action.Pause:if(held){ResetInput();var menu=FindFirstObjectByType<PauseMenu>();if(menu!=null){if(menu.IsPaused)menu.ResumeMatch();else menu.PauseMatch();}}break;}
        }
        public void Look(Vector2 delta){look+=delta*(1920f/Mathf.Max(1,Screen.width));}
        public static void ResetInput(){Left=Right=Brake=Boost=jump=false;look=WalkingStick=Vector2.zero;}
        void OnApplicationFocus(bool focus){if(!focus)ResetInput();}
        void OnDisable(){ResetInput();if(Instance==this)Instance=null;}
    }
}
