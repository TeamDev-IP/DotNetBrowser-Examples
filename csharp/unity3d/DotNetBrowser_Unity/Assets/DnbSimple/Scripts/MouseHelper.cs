using System;
using DotNetBrowser.Geometry;
using DotNetBrowser.Input.Mouse;
using DotNetBrowser.Input.Mouse.Events;
using UnityEngine;

namespace Assets.Scripts
{
    internal class MouseHelper
    {
        private readonly IMouse mouse;
        // Indexed by the MouseButton value.
        private readonly bool[] pressStatus = {false, false, false, false, false};
        private Point lastPoint;

        public float ScrollSpeed = 1000.0f;

        public MouseHelper(IMouse mouse)
        {
            this.mouse = mouse;
        }

        public Size ViewSize { get; set; }

        public Point Point { get; set; }

        private void OnMousePressed(Point location, MouseButton button)
        {
            if (pressStatus[(int) button]) return;

            pressStatus[(int) button] = true;
            MousePressedEventArgs args = new MousePressedEventArgs
            {
                Location = location,
                Button = button,
                ClickCount = 1
            };
            mouse.Pressed.Raise(args);
        }

        private void OnMouseDragged(Point location, MouseButton button)
        {
            MouseDraggedEventArgs args = new MouseDraggedEventArgs
            {
                Location = location,
                Button = button
            };
            mouse.Dragged.Raise(args);
        }

        private void OnMouseReleased(Point location, MouseButton button)
        {
            if (!pressStatus[(int) button]) return;

            pressStatus[(int) button] = false;
            MouseReleasedEventArgs args = new MouseReleasedEventArgs
            {
                Location = location,
                Button = button,
                ClickCount = 1
            };
            mouse.Released.Raise(args);
        }

        public void MouseWheel()
        {
            Point p = Point ?? GetMousePoint();
            if (p != null)
            {
                MouseWheelMovedEventArgs args = new MouseWheelMovedEventArgs
                {
                    Location = p,
                    DeltaY = Input.GetAxis("Mouse ScrollWheel") * ScrollSpeed
                };
                mouse.WheelMoved.Raise(args);
            }
        }

        public void MouseDown()
        {
            MouseEvent(Input.GetMouseButtonDown, OnMousePressed);
        }

        public void MouseUp()
        {
            // The button can be released outside the object. The browser still needs
            // the release, or it keeps the button pressed.
            if (Point == null && GetMousePoint() == null)
            {
                Point = lastPoint;
            }

            MouseEvent(Input.GetMouseButtonUp, OnMouseReleased);
        }

        public void MouseMoved()
        {
            Point point3D = GetMousePoint();
            Point p = Point ?? point3D;

            if (p == null)
            {
                return;
            }

            lastPoint = p;
            // While a button is held, the browser needs drag events, not move events,
            // to select text and move scrollbars.
            int pressed = Array.IndexOf(pressStatus, true);
            if (pressed >= 0)
            {
                OnMouseDragged(p, (MouseButton) pressed);
                return;
            }

            MouseMovedEventArgs args = new MouseMovedEventArgs
            {
                Location = p
            };
            mouse.Moved.Raise(args);
        }

        private Point GetMousePoint()
        {
            if (Camera.main != null)
            {
                Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out RaycastHit hit))
                {
                    int x = (int)(ViewSize.Width * hit.textureCoord.x);
                    int y = (int)(ViewSize.Height * hit.textureCoord.y);
                    return new Point(x, y);
                }
            }

            return null;
        }

        private void MouseEvent(Func<int, bool> mouseButtonUsed, Action<Point, MouseButton> mouseAction)
        {
            Point p = Point ?? GetMousePoint();
            Point = null;

            if (p != null)
            {
                lastPoint = p;
                if (mouseButtonUsed(0)) mouseAction(p, MouseButton.Left);
                if (mouseButtonUsed(1)) mouseAction(p, MouseButton.Right);
                if (mouseButtonUsed(2)) mouseAction(p, MouseButton.Middle);
            }
        }
    }
}