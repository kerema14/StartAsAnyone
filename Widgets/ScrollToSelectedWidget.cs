using TaleWorlds.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.GauntletUI.GamepadNavigation;
using TaleWorlds.InputSystem;

namespace StartAsAnyone
{
    /// <summary>
    /// Brings a list's selected row into view each time <see cref="Request"/> changes. The game
    /// only scrolls to a row on its own when a controller moves onto it.
    /// Also starts a controller on that row when the screen opens. Left alone, the game picks
    /// whatever is closest to where the cursor was on the screen before.
    /// </summary>
    public class ScrollToSelectedWidget : Widget
    {
        // New rows and the selected one take a moment to grow to their full height, which
        // pushes everything below them down, so keep following the row until they are done.
        private const float FollowSeconds = 0.35f;

        private int _request;
        private float _secondsLeft;
        private bool _wasShown;
        private bool _moveCursor;

        public ScrollablePanel? Panel { get; set; }
        public Widget? List { get; set; }

        public int Request
        {
            get => _request;
            set
            {
                if (_request != value)
                {
                    _request = value;
                    _secondsLeft = FollowSeconds;
                }
            }
        }

        public ScrollToSelectedWidget(UIContext context) : base(context)
        {
            WidthSizePolicy = SizePolicy.Fixed;
            HeightSizePolicy = SizePolicy.Fixed;
            IsVisible = false;
        }

        protected override void OnLateUpdate(float dt)
        {
            base.OnLateUpdate(dt);

            bool shown = ParentWidget != null && ParentWidget.IsRecursivelyVisible();
            if (shown && !_wasShown && Input.IsGamepadActive)
            {
                _moveCursor = true;
                _secondsLeft = FollowSeconds;
            }
            _wasShown = shown;

            if (_secondsLeft <= 0f || Panel == null || List == null)
            {
                _moveCursor = false;
                return;
            }
            _secondsLeft -= dt;

            foreach (Widget child in List.Children)
            {
                if (child is ButtonWidget { IsSelected: true })
                {
                    Panel.ScrollToChild(child);
                    if (_moveCursor && GauntletGamepadNavigationManager.Instance.TryNavigateTo(child))
                    {
                        _moveCursor = false;
                    }
                    return;
                }
            }
        }
    }
}
