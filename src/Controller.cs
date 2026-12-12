using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace SaveStudio
{
    internal sealed partial class Studio
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct GamepadState
        {
            public uint Packet;
            public ushort Buttons;
            public byte LeftTrigger, RightTrigger;
            public short LeftX, LeftY, RightX, RightY;
        }

        [DllImport("xinput1_4.dll")]
        private static extern uint XInputGetState(uint index, out GamepadState state);

        private Window controllerDialog;
        private int controllerIndex = -1;
        private bool controllerPrimed;
        private ushort previousButtons;
        private int previousDirection;
        private DateTime repeatAfter;
        private static readonly string[] ControllerPages = { "Home", "Launch", "Editor", "Store", "Backup", "Vodka", "Dashboard", "Watch" };
        private static readonly string[] ControllerFocus = { "FindTool", "LaunchS", "Slots", "StoreSearch", "Backups", "VodkaLatest", "DashboardLarp", "WatchRefresh" };

        private void BindController()
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
            timer.Tick += (_, __) => PollController(timer);
            window.ContentRendered += (_, __) => timer.Start();
            window.Closed += (_, __) => timer.Stop();
        }

        private void PollController(DispatcherTimer timer)
        {
            var active = controllerDialog ?? window;
            if (!active.IsActive || busy)
            {
                controllerPrimed = false;
                return;
            }

            var state = new GamepadState();
            try
            {
                if (controllerIndex < 0)
                {
                    for (uint i = 0; i < 4; i++)
                        if (XInputGetState(i, out state) == 0) { controllerIndex = (int)i; break; }
                    if (controllerIndex < 0) return;
                }
                else if (XInputGetState((uint)controllerIndex, out state) != 0)
                {
                    controllerIndex = -1;
                    controllerPrimed = false;
                    return;
                }
            }
            catch (DllNotFoundException) { timer.Stop(); return; }
            catch (EntryPointNotFoundException) { timer.Stop(); return; }

            int direction = (state.Buttons & 1) != 0 || state.LeftY > 18000 ? 1 :
                (state.Buttons & 2) != 0 || state.LeftY < -18000 ? 2 :
                (state.Buttons & 4) != 0 || state.LeftX < -18000 ? 3 :
                (state.Buttons & 8) != 0 || state.LeftX > 18000 ? 4 : 0;
            ushort pressed = (ushort)(state.Buttons & ~previousButtons);
            previousButtons = state.Buttons;
            if (!controllerPrimed)
            {
                controllerPrimed = true;
                previousDirection = direction;
                repeatAfter = DateTime.UtcNow.AddMilliseconds(350);
                return;
            }

            if ((pressed & 0x2000) != 0)
            {
                if (controllerDialog != null) controllerDialog.Close();
                else if (Keyboard.FocusedElement is ComboBox && ((ComboBox)Keyboard.FocusedElement).IsDropDownOpen)
                    ((ComboBox)Keyboard.FocusedElement).IsDropDownOpen = false;
                else OpenControllerPage(0);
                return;
            }
            if (controllerDialog == null && (pressed & 0x0310) != 0)
            {
                int pageIndex = Array.IndexOf(ControllerPages, page);
                int next = (pressed & 0x10) != 0 ? 1 :
                    (Math.Max(pageIndex, 0) + ((pressed & 0x0100) != 0 ? -1 : 1) + ControllerPages.Length) % ControllerPages.Length;
                OpenControllerPage(next);
                return;
            }

            var focus = Keyboard.FocusedElement as FrameworkElement;
            if ((pressed & 0x1000) != 0)
            {
                if (focus == null || Window.GetWindow(focus) != active)
                {
                    active.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                    return;
                }
                if (focus is ComboBox)
                {
                    var combo = (ComboBox)focus;
                    combo.IsDropDownOpen = !combo.IsDropDownOpen;
                    return;
                }
                var peer = UIElementAutomationPeer.CreatePeerForElement(focus);
                if (peer != null)
                {
                    var invoke = peer.GetPattern(PatternInterface.Invoke) as IInvokeProvider;
                    var toggle = peer.GetPattern(PatternInterface.Toggle) as IToggleProvider;
                    if (invoke != null) invoke.Invoke();
                    else if (toggle != null) toggle.Toggle();
                }
                return;
            }

            var now = DateTime.UtcNow;
            bool changed = direction != previousDirection;
            previousDirection = direction;
            if (direction == 0 || (!changed && now < repeatAfter)) return;
            repeatAfter = now.AddMilliseconds(changed ? 350 : 130);
            if (focus == null || Window.GetWindow(focus) != active)
            {
                active.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                return;
            }
            var request = new TraversalRequest(new[] { FocusNavigationDirection.Up, FocusNavigationDirection.Down,
                FocusNavigationDirection.Left, FocusNavigationDirection.Right }[direction - 1]);
            if (!focus.MoveFocus(request))
                focus.MoveFocus(new TraversalRequest(direction == 1 || direction == 3 ?
                    FocusNavigationDirection.Previous : FocusNavigationDirection.Next));
        }

        private void OpenControllerPage(int index)
        {
            ShowPage(ControllerPages[index]);
            var target = Get<FrameworkElement>(ControllerFocus[index]);
            if (!target.Focus()) Get<Button>("HomeRail").Focus();
        }
    }
}
