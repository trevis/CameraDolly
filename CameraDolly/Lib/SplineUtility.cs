using System.Collections.Generic;
using System.Numerics;

namespace CameraDolly
{
    /// <summary>
    /// Shared utility methods for spline interpolation and path calculations.
    /// </summary>
    public static class SplineUtility
    {
        /// <summary>
        /// Squad (Spherical and Quadrangle) interpolation for smooth quaternion curves.
        /// This is the quaternion equivalent of Catmull-Rom for positions.
        /// </summary>
        /// <param name="q0">Quaternion before start (for tangent calculation)</param>
        /// <param name="q1">Start quaternion</param>
        /// <param name="q2">End quaternion</param>
        /// <param name="q3">Quaternion after end (for tangent calculation)</param>
        /// <param name="t">Interpolation parameter [0, 1]</param>
        /// <returns>Smoothly interpolated quaternion</returns>
        public static Quaternion Squad(Quaternion q0, Quaternion q1, Quaternion q2, Quaternion q3, float t)
        {
            // Ensure quaternions are in the same hemisphere to avoid long-path interpolation
            q0 = EnsureSameHemisphere(q1, q0);
            q2 = EnsureSameHemisphere(q1, q2);
            q3 = EnsureSameHemisphere(q2, q3);

            // Calculate intermediate control points (squad tangents)
            Quaternion s1 = CalculateSquadIntermediate(q0, q1, q2);
            Quaternion s2 = CalculateSquadIntermediate(q1, q2, q3);

            // Perform Squad interpolation: Slerp(Slerp(q1, q2, t), Slerp(s1, s2, t), 2t(1-t))
            Quaternion slerpQ = Quaternion.Slerp(q1, q2, t);
            Quaternion slerpS = Quaternion.Slerp(s1, s2, t);

            // The blend factor 2t(1-t) gives maximum influence at t=0.5
            float blend = 2.0f * t * (1.0f - t);
            return Quaternion.Slerp(slerpQ, slerpS, blend);
        }

        /// <summary>
        /// Calculates the intermediate control point for Squad interpolation.
        /// </summary>
        private static Quaternion CalculateSquadIntermediate(Quaternion qPrev, Quaternion qCurr, Quaternion qNext)
        {
            // Ensure same hemisphere
            qPrev = EnsureSameHemisphere(qCurr, qPrev);
            qNext = EnsureSameHemisphere(qCurr, qNext);

            Quaternion qCurrInv = Quaternion.Inverse(qCurr);

            // Log of the relative rotations
            Quaternion logPrev = QuaternionLog(qCurrInv * qPrev);
            Quaternion logNext = QuaternionLog(qCurrInv * qNext);

            // Average and negate, then scale by -1/4
            Quaternion avg = new Quaternion(
                -0.25f * (logPrev.X + logNext.X),
                -0.25f * (logPrev.Y + logNext.Y),
                -0.25f * (logPrev.Z + logNext.Z),
                0
            );

            return Quaternion.Normalize(qCurr * QuaternionExp(avg));
        }

        /// <summary>
        /// Ensures quaternion b is in the same hemisphere as quaternion a.
        /// </summary>
        private static Quaternion EnsureSameHemisphere(Quaternion a, Quaternion b)
        {
            float dot = Quaternion.Dot(a, b);
            return dot < 0 ? new Quaternion(-b.X, -b.Y, -b.Z, -b.W) : b;
        }

        /// <summary>
        /// Quaternion logarithm (returns a pure quaternion).
        /// </summary>
        private static Quaternion QuaternionLog(Quaternion q)
        {
            q = Quaternion.Normalize(q);
            float sinAngle = (float)System.Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z);

            if (sinAngle > 0.0001f)
            {
                float angle = (float)System.Math.Atan2(sinAngle, q.W);
                float coeff = angle / sinAngle;
                return new Quaternion(q.X * coeff, q.Y * coeff, q.Z * coeff, 0);
            }

            return new Quaternion(q.X, q.Y, q.Z, 0);
        }

        /// <summary>
        /// Quaternion exponential (converts pure quaternion back to unit quaternion).
        /// </summary>
        private static Quaternion QuaternionExp(Quaternion q)
        {
            float angle = (float)System.Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z);

            if (angle > 0.0001f)
            {
                float sinAngle = (float)System.Math.Sin(angle);
                float cosAngle = (float)System.Math.Cos(angle);
                float coeff = sinAngle / angle;
                return Quaternion.Normalize(new Quaternion(q.X * coeff, q.Y * coeff, q.Z * coeff, cosAngle));
            }

            return Quaternion.Identity;
        }

        /// <summary>
        /// Catmull-Rom spline interpolation between four control points.
        /// </summary>
        /// <param name="p0">First control point (before start)</param>
        /// <param name="p1">Start point</param>
        /// <param name="p2">End point</param>
        /// <param name="p3">Last control point (after end)</param>
        /// <param name="t">Interpolation parameter [0, 1]</param>
        /// <returns>Interpolated position</returns>
        public static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;

            return 0.5f * (
                (2.0f * p1) +
                (p2 - p0) * t +
                (2.0f * p0 - 5.0f * p1 + 4.0f * p2 - p3) * t2 +
                (3.0f * p1 - 3.0f * p2 + p3 - p0) * t3);
        }

        /// <summary>
        /// Calculates the arc length of a spline segment using numerical integration.
        /// </summary>
        /// <param name="items">Timeline items list</param>
        /// <param name="segmentIndex">Index of the segment (0-based)</param>
        /// <param name="steps">Number of integration steps (higher = more accurate)</param>
        /// <returns>Approximate arc length of the segment</returns>
        public static float GetSegmentLength(IList<TimelineItem> items, int segmentIndex, int steps = 20)
        {
            if (segmentIndex < 0 || segmentIndex >= items.Count - 1) return 0;

            Vector3 p0 = segmentIndex > 0
                ? items[segmentIndex - 1].GetGlobalPosition()
                : items[segmentIndex].GetGlobalPosition();
            Vector3 p1 = items[segmentIndex].GetGlobalPosition();
            Vector3 p2 = items[segmentIndex + 1].GetGlobalPosition();
            Vector3 p3 = segmentIndex < items.Count - 2
                ? items[segmentIndex + 2].GetGlobalPosition()
                : p2;

            float length = 0;
            Vector3 lastPos = p1;

            for (int s = 1; s <= steps; s++)
            {
                float t = s / (float)steps;
                Vector3 currentPos = CatmullRom(p0, p1, p2, p3, t);
                length += Vector3.Distance(lastPos, currentPos);
                lastPos = currentPos;
            }

            return length;
        }

        /// <summary>
        /// Calculates the total duration of all segments in the path.
        /// Duration = distance / speed for each segment.
        /// </summary>
        /// <param name="items">Timeline items list</param>
        /// <param name="steps">Integration steps per segment</param>
        /// <returns>Total duration in seconds</returns>
        public static float CalculateTotalDuration(IList<TimelineItem> items, int steps = 20)
        {
            if (items.Count < 2) return 0;

            float total = 0;
            for (int i = 0; i < items.Count - 1; i++)
            {
                float dist = GetSegmentLength(items, i, steps);
                float speed = items[i].Speed;
                if (speed <= 0.001f) speed = 0.001f;
                total += dist / speed;
            }

            return total;
        }

        public static Vector3 GetGlobalPositionAtTime(IList<TimelineItem> items, float time)
        {
            if (items.Count < 2) return Vector3.Zero;

            float t = time;
            for (int i = 0; i < items.Count - 1; i++)
            {
                float dist = GetSegmentLength(items, i);
                float speed = items[i].Speed;
                if (speed <= 0.001f) speed = 0.001f;
                float duration = dist / speed;

                if (t <= duration)
                {
                    float segT = t / duration;
                    if (segT < 0) segT = 0;
                    if (segT > 1) segT = 1;

                    Vector3 p0 = i > 0
                        ? items[i - 1].GetGlobalPosition()
                        : items[i].GetGlobalPosition();
                    Vector3 p1 = items[i].GetGlobalPosition();
                    Vector3 p2 = items[i + 1].GetGlobalPosition();
                    Vector3 p3 = i < items.Count - 2 ? items[i + 2].GetGlobalPosition() : p2;

                    return CatmullRom(p0, p1, p2, p3, segT);
                }

                t -= duration;
            }

            // Fallback to end
            return items[items.Count - 1].GetGlobalPosition();
        }
    }
}
