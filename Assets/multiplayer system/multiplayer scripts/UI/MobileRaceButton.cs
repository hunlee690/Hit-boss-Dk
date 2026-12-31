using UnityEngine;
using UnityEngine.EventSystems;
namespace HitBoss.Multiplayer.Skate
{
    public sealed class MobileRaceButton : MonoBehaviour,IPointerDownHandler,IPointerUpHandler,IDragHandler,IInitializePotentialDragHandler
    {
        // Preserve saved button values; 4 was the removed melee action.
        public enum Action {Left=0,Right=1,Jump=2,Slide=3,Item=5,Boost=6,Brake=7,Pause=8,Look=9,Forward=10,WalkingJump=11}
        public Action action;
        public MobileRaceControls controls;
        int pointer=int.MinValue;
        public void OnInitializePotentialDrag(PointerEventData e){e.useDragThreshold=false;}
        public void OnPointerDown(PointerEventData e){if(pointer!=int.MinValue)return;pointer=e.pointerId;controls.Press(action,true);}
        public void OnPointerUp(PointerEventData e){if(pointer!=e.pointerId)return;pointer=int.MinValue;controls.Press(action,false);}
        public void OnDrag(PointerEventData e){if(pointer==e.pointerId&&(action==Action.Look||action==Action.Item))controls.Look(e.delta);}
        internal void ReleasePointer()
        {
            if (pointer == int.MinValue) return;
            pointer = int.MinValue;
            if (controls != null) controls.Press(action, false);
        }
        void OnDisable()=>ReleasePointer();
    }
}
