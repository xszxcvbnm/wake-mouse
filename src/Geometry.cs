using System;
using System.Drawing;

namespace WakeMouse
{
    /// <summary>A double-precision point used for the smooth cursor trajectory.</summary>
    internal struct OrbitPoint
    {
        public double X;
        public double Y;

        public OrbitPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// Describes the complete, deterministic cursor path: a short eased glide onto a circle,
    /// a gentle spin-up, then a constant-speed circle. All coordinates are physical pixels.
    /// The plan never puts the orbiting part of the path outside the monitor work area.
    /// </summary>
    internal sealed class OrbitPlan
    {
        public const double SpinUpSeconds = 0.55;
        private const double BaseDockSpeedDips = 360.0;

        public OrbitPoint StartPoint { get; private set; }
        public OrbitPoint Center { get; private set; }
        public int RadiusPixels { get; private set; }
        public double PeriodSeconds { get; private set; }
        public int DirectionSign { get; private set; }
        public Rectangle WorkArea { get; private set; }
        public double Dpi { get; private set; }
        public double StartAngle { get; private set; }
        public OrbitPoint OrbitStart { get; private set; }
        public double DockingSeconds { get; private set; }
        public double LeadInSeconds { get { return DockingSeconds + SpinUpSeconds; } }
        public double AngularVelocity { get { return DirectionSign * (2.0 * Math.PI / PeriodSeconds); } }

        public static OrbitPlan Create(Point pointer, Rectangle workArea, int radiusDips,
            double periodSeconds, bool clockwise, double dpi)
        {
            if (workArea.Width < 8 || workArea.Height < 8)
            {
                throw new ArgumentException("The available work area is too small to orbit safely.");
            }
            if (periodSeconds < 0.5 || periodSeconds > 30.0)
            {
                throw new ArgumentOutOfRangeException("periodSeconds");
            }
            if (dpi < 48.0 || dpi > 960.0) dpi = 96.0;
            if (radiusDips < 8) radiusDips = 8;

            double scale = dpi / 96.0;
            double requested = radiusDips * scale;
            double halfShort = Math.Min(workArea.Width, workArea.Height) / 2.0;
            double safeMargin = 12.0 * scale;
            int radius;
            int margin;

            if (halfShort - safeMargin >= 4.0)
            {
                radius = (int)Math.Floor(Math.Min(requested, halfShort - safeMargin));
                if (radius < 2) radius = 2;
                margin = (int)Math.Ceiling(safeMargin);
            }
            else
            {
                // Extremely small work area: keep a valid circle with a one-pixel clearance.
                radius = Math.Max(1, (int)Math.Floor(halfShort - 1.0));
                margin = 1;
            }

            int minCenterX = workArea.Left + radius + margin;
            int maxCenterX = workArea.Right - 1 - radius - margin;
            int minCenterY = workArea.Top + radius + margin;
            int maxCenterY = workArea.Bottom - 1 - radius - margin;
            int centerX;
            int centerY;

            if (minCenterX > maxCenterX)
            {
                centerX = workArea.Left + workArea.Width / 2;
            }
            else
            {
                centerX = Clamp(pointer.X, minCenterX, maxCenterX);
            }
            if (minCenterY > maxCenterY)
            {
                centerY = workArea.Top + workArea.Height / 2;
            }
            else
            {
                centerY = Clamp(pointer.Y, minCenterY, maxCenterY);
            }

            double dx = pointer.X - centerX;
            double dy = pointer.Y - centerY;
            double startAngle = (Math.Abs(dx) < 0.5 && Math.Abs(dy) < 0.5) ? 0.0 : Math.Atan2(dy, dx);
            double orbitStartX = centerX + radius * Math.Cos(startAngle);
            double orbitStartY = centerY + radius * Math.Sin(startAngle);
            double dockDx = orbitStartX - pointer.X;
            double dockDy = orbitStartY - pointer.Y;
            double dockDistance = Math.Sqrt(dockDx * dockDx + dockDy * dockDy);
            double dockingSeconds = 0.0;
            if (dockDistance >= 0.5)
            {
                dockingSeconds = Clamp(dockDistance / (BaseDockSpeedDips * scale), 0.16, 0.55);
            }

            OrbitPlan plan = new OrbitPlan();
            plan.StartPoint = new OrbitPoint(pointer.X, pointer.Y);
            plan.Center = new OrbitPoint(centerX, centerY);
            plan.RadiusPixels = radius;
            plan.PeriodSeconds = periodSeconds;
            plan.DirectionSign = clockwise ? 1 : -1;
            plan.WorkArea = workArea;
            plan.Dpi = dpi;
            plan.StartAngle = startAngle;
            plan.OrbitStart = new OrbitPoint(orbitStartX, orbitStartY);
            plan.DockingSeconds = dockingSeconds;
            return plan;
        }

        /// <summary>Gets the cursor position (physical pixels) at the given time after activation.</summary>
        public OrbitPoint PositionAt(double seconds)
        {
            if (seconds <= 0.0 || double.IsNaN(seconds))
            {
                return StartPoint;
            }

            if (DockingSeconds > 0.0 && seconds < DockingSeconds)
            {
                double u = seconds / DockingSeconds;
                double eased = EaseInOutQuint(u);
                return new OrbitPoint(
                    StartPoint.X + (OrbitStart.X - StartPoint.X) * eased,
                    StartPoint.Y + (OrbitStart.Y - StartPoint.Y) * eased);
            }

            double angle = AngleAt(seconds);
            return new OrbitPoint(
                Center.X + RadiusPixels * Math.Cos(angle),
                Center.Y + RadiusPixels * Math.Sin(angle));
        }

        /// <summary>Gets the angular position (radians) used by the HUD animation.</summary>
        public double AngleAt(double seconds)
        {
            if (seconds <= DockingSeconds)
            {
                return StartAngle;
            }

            double onCircle = seconds - DockingSeconds;
            double omega = AngularVelocity;
            if (onCircle < SpinUpSeconds)
            {
                double u = onCircle / SpinUpSeconds;
                double integral = u * u * u * u * (2.5 + u * (-3.0 + u));
                return StartAngle + omega * SpinUpSeconds * integral;
            }

            return StartAngle + omega * (0.5 * SpinUpSeconds + (onCircle - SpinUpSeconds));
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        /// <summary>Quintic smootherstep: zero velocity and acceleration at both ends.</summary>
        internal static double EaseInOutQuint(double u)
        {
            if (u <= 0.0) return 0.0;
            if (u >= 1.0) return 1.0;
            return u * u * u * (u * (u * 6.0 - 15.0) + 10.0);
        }
    }
}
