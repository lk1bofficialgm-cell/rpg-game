// three.js r180 curves in C#: Curve, the 2D curves (Line, QuadraticBezier, CubicBezier, Ellipse, Arc, Spline),
// the 3D curves (Line3, QuadraticBezier3, CubicBezier3, CatmullRom3), CurvePath, Path and Shape.
// Ported line by line from three/src/extras/core/*.js and three/src/extras/curves/*.js.
// three.js has one untyped Curve class for 2D and 3D points; here it is Curve<Vector2> / Curve<Vector3>.
// Pure C#: nothing from UnityEngine in this file.
using System;
using System.Collections.Generic;
using SM = System.Math;

public static partial class THREE
{
    /// <summary>JS Number.EPSILON (2^-52). Not the same thing as C# double.Epsilon.</summary>
    internal const double NumberEPSILON = 2.220446049250313e-16;

    /// <summary>three/src/extras/core/Interpolations.js</summary>
    public static class Interpolations
    {
        public static double CatmullRom(double t, double p0, double p1, double p2, double p3)
        {
            double v0 = (p2 - p0) * 0.5;
            double v1 = (p3 - p1) * 0.5;
            double t2 = t * t;
            double t3 = t * t2;
            return (2 * p1 - 2 * p2 + v0 + v1) * t3 + (-3 * p1 + 3 * p2 - 2 * v0 - v1) * t2 + v0 * t + p1;
        }

        static double QuadraticBezierP0(double t, double p) { double k = 1 - t; return k * k * p; }
        static double QuadraticBezierP1(double t, double p) { return 2 * (1 - t) * t * p; }
        static double QuadraticBezierP2(double t, double p) { return t * t * p; }
        public static double QuadraticBezier(double t, double p0, double p1, double p2)
        {
            return QuadraticBezierP0(t, p0) + QuadraticBezierP1(t, p1) + QuadraticBezierP2(t, p2);
        }

        static double CubicBezierP0(double t, double p) { double k = 1 - t; return k * k * k * p; }
        static double CubicBezierP1(double t, double p) { double k = 1 - t; return 3 * k * k * t * p; }
        static double CubicBezierP2(double t, double p) { return 3 * (1 - t) * t * t * p; }
        static double CubicBezierP3(double t, double p) { return t * t * t * p; }
        public static double CubicBezier(double t, double p0, double p1, double p2, double p3)
        {
            return CubicBezierP0(t, p0) + CubicBezierP1(t, p1) + CubicBezierP2(t, p2) + CubicBezierP3(t, p3);
        }
    }

    /// <summary>three.js Curve. T is Vector2 or Vector3.</summary>
    public abstract class Curve<T> where T : class
    {
        public string type = "Curve";
        /// <summary>How many pieces the curve is cut into when its length is measured.</summary>
        public double arcLengthDivisions = 200;
        public bool needsUpdate = false;
        public List<double> cacheArcLengths = null;

        public virtual bool isEllipseCurve { get { return false; } }
        public virtual bool isLineCurve { get { return false; } }
        public virtual bool isLineCurve3 { get { return false; } }
        public virtual bool isSplineCurve { get { return false; } }

        // the little bit of vector maths the base class needs, per point type
        protected abstract double _distance(T a, T b);
        /// <summary>target.copy(pt2).sub(pt1).normalize() (a new vector when target is null)</summary>
        protected abstract T _tangent(T pt1, T pt2, T target);

        /// <summary>The point at t (0..1) along the curve's own parameter.</summary>
        public abstract T getPoint(double t, T optionalTarget = null);

        /// <summary>The point at u (0..1) of the curve's length.</summary>
        public virtual T getPointAt(double u, T optionalTarget = null)
        {
            double t = getUtoTmapping(u);
            return getPoint(t, optionalTarget);
        }

        public virtual List<T> getPoints(double divisions = 5)
        {
            var points = new List<T>();
            for (int d = 0; d <= divisions; d++)
            {
                points.Add(getPoint(d / divisions));
            }
            return points;
        }

        public virtual List<T> getSpacedPoints(double divisions = 5)
        {
            var points = new List<T>();
            for (int d = 0; d <= divisions; d++)
            {
                points.Add(getPointAt(d / divisions));
            }
            return points;
        }

        public virtual double getLength()
        {
            var lengths = getLengths();
            return lengths[lengths.Count - 1];
        }

        public virtual List<double> getLengths(double? divisions = null)
        {
            double div = divisions ?? arcLengthDivisions;

            if (cacheArcLengths != null && (cacheArcLengths.Count == div + 1) && !needsUpdate)
            {
                return cacheArcLengths;
            }

            needsUpdate = false;

            var cache = new List<double>();
            T current, last = getPoint(0);
            double sum = 0;

            cache.Add(0);

            for (int p = 1; p <= div; p++)
            {
                current = getPoint(p / div);
                sum += _distance(current, last);
                cache.Add(sum);
                last = current;
            }

            cacheArcLengths = cache;

            return cache; // { sums: cache, sum: sum }; Sum is in the last element.
        }

        public virtual void updateArcLengths()
        {
            needsUpdate = true;
            getLengths();
        }

        // JS array read: undefined (NaN in sums) outside the array
        static double at(List<double> a, int i) { return i >= 0 && i < a.Count ? a[i] : double.NaN; }

        /// <summary>Given u (0..1) of the length, the t to pass to getPoint.</summary>
        public double getUtoTmapping(double u, double? distance = null)
        {
            var arcLengths = getLengths();

            int i = 0;
            int il = arcLengths.Count;

            double targetArcLength; // The targeted u distance value to get

            if (distance != null && distance.Value != 0 && !double.IsNaN(distance.Value))
            {
                targetArcLength = distance.Value;
            }
            else
            {
                targetArcLength = u * arcLengths[il - 1];
            }

            // binary search for the index with largest value smaller than target u distance
            int low = 0, high = il - 1; double comparison;

            while (low <= high)
            {
                i = (int)SM.Floor(low + (high - low) / 2.0); // less likely to overflow, though probably not issue here, JS doesn't really have integers, all numbers are floats

                comparison = arcLengths[i] - targetArcLength;

                if (comparison < 0)
                {
                    low = i + 1;
                }
                else if (comparison > 0)
                {
                    high = i - 1;
                }
                else
                {
                    high = i;
                    break;
                    // DONE
                }
            }

            i = high;

            if (at(arcLengths, i) == targetArcLength)
            {
                return (double)i / (il - 1);
            }

            // we could get finer grain at lengths, or use simple interpolation between two points
            double lengthBefore = at(arcLengths, i);
            double lengthAfter = at(arcLengths, i + 1);

            double segmentLength = lengthAfter - lengthBefore;

            // determine where we are between the 'before' and 'after' points
            double segmentFraction = (targetArcLength - lengthBefore) / segmentLength;

            // add that fractional amount to t
            double t = (i + segmentFraction) / (il - 1);

            return t;
        }

        /// <summary>A unit vector along the curve at t. Curves that know better override this.</summary>
        public virtual T getTangent(double t, T optionalTarget = null)
        {
            const double delta = 0.0001;
            double t1 = t - delta;
            double t2 = t + delta;

            // Capping in case of danger
            if (t1 < 0) t1 = 0;
            if (t2 > 1) t2 = 1;

            T pt1 = getPoint(t1);
            T pt2 = getPoint(t2);

            return _tangent(pt1, pt2, optionalTarget);
        }

        public virtual T getTangentAt(double u, T optionalTarget = null)
        {
            double t = getUtoTmapping(u);
            return getTangent(t, optionalTarget);
        }

        public abstract Curve<T> clone();

        public Curve<T> copy(Curve<T> source)
        {
            arcLengthDivisions = source.arcLengthDivisions;
            return this;
        }
    }

    /// <summary>A curve of Vector2 points.</summary>
    public abstract class Curve2 : Curve<Vector2>
    {
        protected override double _distance(Vector2 a, Vector2 b) { return a.distanceTo(b); }
        protected override Vector2 _tangent(Vector2 pt1, Vector2 pt2, Vector2 target) { return (target ?? new Vector2()).copy(pt2).sub(pt1).normalize(); }
    }

    /// <summary>A curve of Vector3 points.</summary>
    public abstract class Curve3 : Curve<Vector3>
    {
        protected override double _distance(Vector3 a, Vector3 b) { return a.distanceTo(b); }
        protected override Vector3 _tangent(Vector3 pt1, Vector3 pt2, Vector3 target) { return (target ?? new Vector3()).copy(pt2).sub(pt1).normalize(); }
    }

    // ---------------------------------------------------------------- 2D curves

    public class LineCurve : Curve2
    {
        public Vector2 v1, v2;
        public LineCurve(Vector2 v1 = null, Vector2 v2 = null)
        {
            type = "LineCurve";
            this.v1 = v1 ?? new Vector2();
            this.v2 = v2 ?? new Vector2();
        }
        public override bool isLineCurve { get { return true; } }

        public override Vector2 getPoint(double t, Vector2 optionalTarget = null)
        {
            var point = optionalTarget ?? new Vector2();

            if (t == 1)
            {
                point.copy(v2);
            }
            else
            {
                point.copy(v2).sub(v1);
                point.multiplyScalar(t).add(v1);
            }

            return point;
        }

        // Line curve is linear, so we can overwrite default getPointAt
        public override Vector2 getPointAt(double u, Vector2 optionalTarget = null)
        {
            return getPoint(u, optionalTarget);
        }

        public override Vector2 getTangent(double t, Vector2 optionalTarget = null)
        {
            return (optionalTarget ?? new Vector2()).subVectors(v2, v1).normalize();
        }

        public override Vector2 getTangentAt(double u, Vector2 optionalTarget = null)
        {
            return getTangent(u, optionalTarget);
        }

        public override Curve<Vector2> clone() { var c = new LineCurve(); c.copy(this); c.v1.copy(v1); c.v2.copy(v2); return c; }
    }

    public class QuadraticBezierCurve : Curve2
    {
        public Vector2 v0, v1, v2;
        public QuadraticBezierCurve(Vector2 v0 = null, Vector2 v1 = null, Vector2 v2 = null)
        {
            type = "QuadraticBezierCurve";
            this.v0 = v0 ?? new Vector2();
            this.v1 = v1 ?? new Vector2();
            this.v2 = v2 ?? new Vector2();
        }

        public override Vector2 getPoint(double t, Vector2 optionalTarget = null)
        {
            var point = optionalTarget ?? new Vector2();

            point.set(
                Interpolations.QuadraticBezier(t, v0.x, v1.x, v2.x),
                Interpolations.QuadraticBezier(t, v0.y, v1.y, v2.y)
            );

            return point;
        }

        public override Curve<Vector2> clone() { var c = new QuadraticBezierCurve(); c.copy(this); c.v0.copy(v0); c.v1.copy(v1); c.v2.copy(v2); return c; }
    }

    public class CubicBezierCurve : Curve2
    {
        public Vector2 v0, v1, v2, v3;
        public CubicBezierCurve(Vector2 v0 = null, Vector2 v1 = null, Vector2 v2 = null, Vector2 v3 = null)
        {
            type = "CubicBezierCurve";
            this.v0 = v0 ?? new Vector2();
            this.v1 = v1 ?? new Vector2();
            this.v2 = v2 ?? new Vector2();
            this.v3 = v3 ?? new Vector2();
        }

        public override Vector2 getPoint(double t, Vector2 optionalTarget = null)
        {
            var point = optionalTarget ?? new Vector2();

            point.set(
                Interpolations.CubicBezier(t, v0.x, v1.x, v2.x, v3.x),
                Interpolations.CubicBezier(t, v0.y, v1.y, v2.y, v3.y)
            );

            return point;
        }

        public override Curve<Vector2> clone() { var c = new CubicBezierCurve(); c.copy(this); c.v0.copy(v0); c.v1.copy(v1); c.v2.copy(v2); c.v3.copy(v3); return c; }
    }

    public class EllipseCurve : Curve2
    {
        public double aX, aY, xRadius, yRadius, aStartAngle, aEndAngle, aRotation;
        public bool aClockwise;
        public EllipseCurve(double aX = 0, double aY = 0, double xRadius = 1, double yRadius = 1, double aStartAngle = 0, double aEndAngle = SM.PI * 2, bool aClockwise = false, double aRotation = 0)
        {
            type = "EllipseCurve";
            this.aX = aX;
            this.aY = aY;
            this.xRadius = xRadius;
            this.yRadius = yRadius;
            this.aStartAngle = aStartAngle;
            this.aEndAngle = aEndAngle;
            this.aClockwise = aClockwise;
            this.aRotation = aRotation;
        }
        public override bool isEllipseCurve { get { return true; } }

        public override Vector2 getPoint(double t, Vector2 optionalTarget = null)
        {
            var point = optionalTarget ?? new Vector2();

            const double twoPi = SM.PI * 2;
            double deltaAngle = aEndAngle - aStartAngle;
            bool samePoints = SM.Abs(deltaAngle) < NumberEPSILON;

            // ensures that deltaAngle is 0 .. 2 PI
            while (deltaAngle < 0) deltaAngle += twoPi;
            while (deltaAngle > twoPi) deltaAngle -= twoPi;

            if (deltaAngle < NumberEPSILON)
            {
                if (samePoints)
                {
                    deltaAngle = 0;
                }
                else
                {
                    deltaAngle = twoPi;
                }
            }

            if (aClockwise == true && !samePoints)
            {
                if (deltaAngle == twoPi)
                {
                    deltaAngle = -twoPi;
                }
                else
                {
                    deltaAngle = deltaAngle - twoPi;
                }
            }

            double angle = aStartAngle + t * deltaAngle;
            double x = aX + xRadius * SM.Cos(angle);
            double y = aY + yRadius * SM.Sin(angle);

            if (aRotation != 0)
            {
                double cos = SM.Cos(aRotation);
                double sin = SM.Sin(aRotation);

                double tx = x - aX;
                double ty = y - aY;

                // Rotate the point about the center of the ellipse.
                x = tx * cos - ty * sin + aX;
                y = tx * sin + ty * cos + aY;
            }

            return point.set(x, y);
        }

        public override Curve<Vector2> clone() { var c = new EllipseCurve(aX, aY, xRadius, yRadius, aStartAngle, aEndAngle, aClockwise, aRotation); c.copy(this); return c; }
    }

    public class ArcCurve : EllipseCurve
    {
        public ArcCurve(double aX = 0, double aY = 0, double aRadius = 1, double aStartAngle = 0, double aEndAngle = SM.PI * 2, bool aClockwise = false)
            : base(aX, aY, aRadius, aRadius, aStartAngle, aEndAngle, aClockwise)
        {
            type = "ArcCurve";
        }
        public override Curve<Vector2> clone() { var c = new ArcCurve(aX, aY, xRadius, aStartAngle, aEndAngle, aClockwise); c.copy(this); c.yRadius = yRadius; c.aRotation = aRotation; return c; }
    }

    public class SplineCurve : Curve2
    {
        public List<Vector2> points;
        public SplineCurve(IEnumerable<Vector2> points = null)
        {
            type = "SplineCurve";
            this.points = points == null ? new List<Vector2>() : (points as List<Vector2> ?? new List<Vector2>(points));
        }
        public override bool isSplineCurve { get { return true; } }

        public override Vector2 getPoint(double t, Vector2 optionalTarget = null)
        {
            var point = optionalTarget ?? new Vector2();

            double p = (points.Count - 1) * t;

            int intPoint = (int)SM.Floor(p);
            double weight = p - intPoint;

            var p0 = points[intPoint == 0 ? intPoint : intPoint - 1];
            var p1 = points[intPoint];
            var p2 = points[intPoint > points.Count - 2 ? points.Count - 1 : intPoint + 1];
            var p3 = points[intPoint > points.Count - 3 ? points.Count - 1 : intPoint + 2];

            point.set(
                Interpolations.CatmullRom(weight, p0.x, p1.x, p2.x, p3.x),
                Interpolations.CatmullRom(weight, p0.y, p1.y, p2.y, p3.y)
            );

            return point;
        }

        public override Curve<Vector2> clone()
        {
            var c = new SplineCurve(); c.copy(this);
            foreach (var p in points) c.points.Add(p.clone());
            return c;
        }
    }

    // ---------------------------------------------------------------- 3D curves

    public class LineCurve3 : Curve3
    {
        public Vector3 v1, v2;
        public LineCurve3(Vector3 v1 = null, Vector3 v2 = null)
        {
            type = "LineCurve3";
            this.v1 = v1 ?? new Vector3();
            this.v2 = v2 ?? new Vector3();
        }
        public override bool isLineCurve3 { get { return true; } }

        public override Vector3 getPoint(double t, Vector3 optionalTarget = null)
        {
            var point = optionalTarget ?? new Vector3();

            if (t == 1)
            {
                point.copy(v2);
            }
            else
            {
                point.copy(v2).sub(v1);
                point.multiplyScalar(t).add(v1);
            }

            return point;
        }

        // Line curve is linear, so we can overwrite default getPointAt
        public override Vector3 getPointAt(double u, Vector3 optionalTarget = null)
        {
            return getPoint(u, optionalTarget);
        }

        public override Vector3 getTangent(double t, Vector3 optionalTarget = null)
        {
            return (optionalTarget ?? new Vector3()).subVectors(v2, v1).normalize();
        }

        public override Vector3 getTangentAt(double u, Vector3 optionalTarget = null)
        {
            return getTangent(u, optionalTarget);
        }

        public override Curve<Vector3> clone() { var c = new LineCurve3(); c.copy(this); c.v1.copy(v1); c.v2.copy(v2); return c; }
    }

    public class QuadraticBezierCurve3 : Curve3
    {
        public Vector3 v0, v1, v2;
        public QuadraticBezierCurve3(Vector3 v0 = null, Vector3 v1 = null, Vector3 v2 = null)
        {
            type = "QuadraticBezierCurve3";
            this.v0 = v0 ?? new Vector3();
            this.v1 = v1 ?? new Vector3();
            this.v2 = v2 ?? new Vector3();
        }

        public override Vector3 getPoint(double t, Vector3 optionalTarget = null)
        {
            var point = optionalTarget ?? new Vector3();

            point.set(
                Interpolations.QuadraticBezier(t, v0.x, v1.x, v2.x),
                Interpolations.QuadraticBezier(t, v0.y, v1.y, v2.y),
                Interpolations.QuadraticBezier(t, v0.z, v1.z, v2.z)
            );

            return point;
        }

        public override Curve<Vector3> clone() { var c = new QuadraticBezierCurve3(); c.copy(this); c.v0.copy(v0); c.v1.copy(v1); c.v2.copy(v2); return c; }
    }

    public class CubicBezierCurve3 : Curve3
    {
        public Vector3 v0, v1, v2, v3;
        public CubicBezierCurve3(Vector3 v0 = null, Vector3 v1 = null, Vector3 v2 = null, Vector3 v3 = null)
        {
            type = "CubicBezierCurve3";
            this.v0 = v0 ?? new Vector3();
            this.v1 = v1 ?? new Vector3();
            this.v2 = v2 ?? new Vector3();
            this.v3 = v3 ?? new Vector3();
        }

        public override Vector3 getPoint(double t, Vector3 optionalTarget = null)
        {
            var point = optionalTarget ?? new Vector3();

            point.set(
                Interpolations.CubicBezier(t, v0.x, v1.x, v2.x, v3.x),
                Interpolations.CubicBezier(t, v0.y, v1.y, v2.y, v3.y),
                Interpolations.CubicBezier(t, v0.z, v1.z, v2.z, v3.z)
            );

            return point;
        }

        public override Curve<Vector3> clone() { var c = new CubicBezierCurve3(); c.copy(this); c.v0.copy(v0); c.v1.copy(v1); c.v2.copy(v2); c.v3.copy(v3); return c; }
    }

    public class CatmullRomCurve3 : Curve3
    {
        /*
        Based on an optimized c++ solution in
        - http://stackoverflow.com/questions/9489736/catmull-rom-curve-with-no-cusps-and-no-self-intersections/
        - http://ideone.com/NoEbVM
        */
        struct CubicPoly
        {
            double c0, c1, c2, c3;

            /*
             * Compute coefficients for a cubic polynomial
             *   p(s) = c0 + c1*s + c2*s^2 + c3*s^3
             * such that
             *   p(0) = x0, p(1) = x1
             *  and
             *   p'(0) = t0, p'(1) = t1.
             */
            void init(double x0, double x1, double t0, double t1)
            {
                c0 = x0;
                c1 = t0;
                c2 = -3 * x0 + 3 * x1 - 2 * t0 - t1;
                c3 = 2 * x0 - 2 * x1 + t0 + t1;
            }

            public void initCatmullRom(double x0, double x1, double x2, double x3, double tension)
            {
                init(x1, x2, tension * (x2 - x0), tension * (x3 - x1));
            }

            public void initNonuniformCatmullRom(double x0, double x1, double x2, double x3, double dt0, double dt1, double dt2)
            {
                // compute tangents when parameterized in [t1,t2]
                double t1 = (x1 - x0) / dt0 - (x2 - x0) / (dt0 + dt1) + (x2 - x1) / dt1;
                double t2 = (x2 - x1) / dt1 - (x3 - x1) / (dt1 + dt2) + (x3 - x2) / dt2;

                // rescale tangents for parametrization in [0,1]
                t1 *= dt1;
                t2 *= dt1;

                init(x1, x2, t1, t2);
            }

            public double calc(double t)
            {
                double t2 = t * t;
                double t3 = t2 * t;
                return c0 + c1 * t + c2 * t2 + c3 * t3;
            }
        }

        public List<Vector3> points;
        public bool closed;
        /// <summary>"centripetal", "chordal" or "catmullrom"</summary>
        public string curveType;
        public double tension;

        public CatmullRomCurve3(IEnumerable<Vector3> points = null, bool closed = false, string curveType = "centripetal", double tension = 0.5)
        {
            type = "CatmullRomCurve3";
            this.points = points == null ? new List<Vector3>() : (points as List<Vector3> ?? new List<Vector3>(points));
            this.closed = closed;
            this.curveType = curveType;
            this.tension = tension;
        }

        public override Vector3 getPoint(double t, Vector3 optionalTarget = null)
        {
            var point = optionalTarget ?? new Vector3();

            // three.js keeps one module-wide `tmp` (and px/py/pz): when both ends are extrapolated (two points)
            // p0 and p3 are the same object, holding the second value. One tmp per call keeps that behaviour.
            var tmp = new Vector3();
            var px = new CubicPoly(); var py = new CubicPoly(); var pz = new CubicPoly();

            var points = this.points;
            int l = points.Count;

            double p = (l - (closed ? 0 : 1)) * t;
            int intPoint = (int)SM.Floor(p);
            double weight = p - intPoint;

            if (closed)
            {
                intPoint += intPoint > 0 ? 0 : ((int)SM.Floor((double)SM.Abs(intPoint) / l) + 1) * l;
            }
            else if (weight == 0 && intPoint == l - 1)
            {
                intPoint = l - 2;
                weight = 1;
            }

            Vector3 p0, p3; // 4 points (p1 & p2 defined below)

            if (closed || intPoint > 0)
            {
                p0 = points[(intPoint - 1) % l];
            }
            else
            {
                // extrapolate first point
                tmp.subVectors(points[0], points[1]).add(points[0]);
                p0 = tmp;
            }

            var p1 = points[intPoint % l];
            var p2 = points[(intPoint + 1) % l];

            if (closed || intPoint + 2 < l)
            {
                p3 = points[(intPoint + 2) % l];
            }
            else
            {
                // extrapolate last point
                tmp.subVectors(points[l - 1], points[l - 2]).add(points[l - 1]);
                p3 = tmp;
            }

            if (curveType == "centripetal" || curveType == "chordal")
            {
                // init Centripetal / Chordal Catmull-Rom
                double pow = curveType == "chordal" ? 0.5 : 0.25;
                double dt0 = SM.Pow(p0.distanceToSquared(p1), pow);
                double dt1 = SM.Pow(p1.distanceToSquared(p2), pow);
                double dt2 = SM.Pow(p2.distanceToSquared(p3), pow);

                // safety check for repeated points
                if (dt1 < 1e-4) dt1 = 1.0;
                if (dt0 < 1e-4) dt0 = dt1;
                if (dt2 < 1e-4) dt2 = dt1;

                px.initNonuniformCatmullRom(p0.x, p1.x, p2.x, p3.x, dt0, dt1, dt2);
                py.initNonuniformCatmullRom(p0.y, p1.y, p2.y, p3.y, dt0, dt1, dt2);
                pz.initNonuniformCatmullRom(p0.z, p1.z, p2.z, p3.z, dt0, dt1, dt2);
            }
            else if (curveType == "catmullrom")
            {
                px.initCatmullRom(p0.x, p1.x, p2.x, p3.x, tension);
                py.initCatmullRom(p0.y, p1.y, p2.y, p3.y, tension);
                pz.initCatmullRom(p0.z, p1.z, p2.z, p3.z, tension);
            }

            point.set(
                px.calc(weight),
                py.calc(weight),
                pz.calc(weight)
            );

            return point;
        }

        public override Curve<Vector3> clone()
        {
            var c = new CatmullRomCurve3(null, closed, curveType, tension); c.copy(this);
            foreach (var p in points) c.points.Add(p.clone());
            return c;
        }
    }

    // ---------------------------------------------------------------- CurvePath, Path, Shape

    /// <summary>Several curves joined end to end, used as one curve.</summary>
    public abstract class CurvePath<T> : Curve<T> where T : class
    {
        public List<Curve<T>> curves = new List<Curve<T>>();
        /// <summary>Whether getPoints() closes the path by repeating the first point at the end.</summary>
        public bool autoClose = false;
        protected List<double> cacheLengths;

        protected CurvePath() { type = "CurvePath"; }

        protected abstract bool _equals(T a, T b);
        protected abstract Curve<T> _line(T a, T b);

        public void add(Curve<T> curve)
        {
            curves.Add(curve);
        }

        /// <summary>Adds a straight line from the end back to the start, unless they already meet.</summary>
        public CurvePath<T> closePath()
        {
            // Add a line curve if start and end of lines are not connected
            T startPoint = curves[0].getPoint(0);
            T endPoint = curves[curves.Count - 1].getPoint(1);

            if (!_equals(startPoint, endPoint))
            {
                curves.Add(_line(endPoint, startPoint));
            }

            return this;
        }

        // To get accurate point with reference to
        // entire path distance at time t,
        // following has to be done:

        // 1. Length of each sub path have to be known
        // 2. Locate and identify type of curve
        // 3. Get t for the curve
        // 4. Return curve.getPointAt(t')
        public override T getPoint(double t, T optionalTarget = null)
        {
            double d = t * getLength();
            var curveLengths = getCurveLengths();
            int i = 0;

            // To think about boundaries points.

            while (i < curveLengths.Count)
            {
                if (curveLengths[i] >= d)
                {
                    double diff = curveLengths[i] - d;
                    var curve = curves[i];

                    double segmentLength = curve.getLength();
                    double u = segmentLength == 0 ? 0 : 1 - diff / segmentLength;

                    return curve.getPointAt(u, optionalTarget);
                }

                i++;
            }

            return null;

            // loop where sum != 0, sum > d , sum+1 <d
        }

        // We cannot use the default THREE.Curve getPoint() with getLength() because in
        // THREE.Curve, getLength() depends on getPoint() but in THREE.CurvePath
        // getPoint() depends on getLength
        public override double getLength()
        {
            var lens = getCurveLengths();
            return lens[lens.Count - 1];
        }

        // cacheLengths must be recalculated.
        public override void updateArcLengths()
        {
            needsUpdate = true;
            cacheLengths = null;
            getCurveLengths();
        }

        /// <summary>The running total of the curves' lengths.</summary>
        public List<double> getCurveLengths()
        {
            // We use cache values if curves and cache array are same length
            if (cacheLengths != null && cacheLengths.Count == curves.Count)
            {
                return cacheLengths;
            }

            // Get length of sub-curve
            // Push sums into cached array
            var lengths = new List<double>();
            double sums = 0;

            for (int i = 0, l = curves.Count; i < l; i++)
            {
                sums += curves[i].getLength();
                lengths.Add(sums);
            }

            cacheLengths = lengths;

            return lengths;
        }

        public override List<T> getSpacedPoints(double divisions = 40)
        {
            var points = new List<T>();

            for (int i = 0; i <= divisions; i++)
            {
                points.Add(getPoint(i / divisions));
            }

            if (autoClose)
            {
                points.Add(points[0]);
            }

            return points;
        }

        public override List<T> getPoints(double divisions = 12)
        {
            var points = new List<T>();
            T last = null;

            for (int i = 0; i < curves.Count; i++)
            {
                var curve = curves[i];
                double resolution = curve.isEllipseCurve ? divisions * 2
                    : (curve.isLineCurve || curve.isLineCurve3) ? 1
                        : curve.isSplineCurve ? divisions * ((SplineCurve)(object)curve).points.Count
                            : divisions;

                var pts = curve.getPoints(resolution);

                for (int j = 0; j < pts.Count; j++)
                {
                    T point = pts[j];

                    if (last != null && _equals(last, point)) continue; // ensures no consecutive points are duplicates

                    points.Add(point);
                    last = point;
                }
            }

            if (autoClose && points.Count > 1 && !_equals(points[points.Count - 1], points[0]))
            {
                points.Add(points[0]);
            }

            return points;
        }

        protected void copyCurves(CurvePath<T> source)
        {
            copy(source);
            curves = new List<Curve<T>>();
            for (int i = 0, l = source.curves.Count; i < l; i++) curves.Add(source.curves[i].clone());
            autoClose = source.autoClose;
        }
    }

    /// <summary>A 2D outline built with canvas-like calls (moveTo, lineTo, bezierCurveTo ...).</summary>
    public class Path : CurvePath<Vector2>
    {
        public Vector2 currentPoint = new Vector2();

        public Path(IEnumerable<Vector2> points = null)
        {
            type = "Path";
            if (points != null)
            {
                setFromPoints(points);
            }
        }

        protected override double _distance(Vector2 a, Vector2 b) { return a.distanceTo(b); }
        protected override Vector2 _tangent(Vector2 pt1, Vector2 pt2, Vector2 target) { return (target ?? new Vector2()).copy(pt2).sub(pt1).normalize(); }
        protected override bool _equals(Vector2 a, Vector2 b) { return a.equals(b); }
        protected override Curve<Vector2> _line(Vector2 a, Vector2 b) { return new LineCurve(a, b); }

        /// <summary>Straight lines through the given points.</summary>
        public Path setFromPoints(IEnumerable<Vector2> pts)
        {
            var points = pts as IList<Vector2> ?? new List<Vector2>(pts);

            moveTo(points[0].x, points[0].y);

            for (int i = 1, l = points.Count; i < l; i++)
            {
                lineTo(points[i].x, points[i].y);
            }

            return this;
        }

        public Path moveTo(double x, double y)
        {
            currentPoint.set(x, y); // TODO consider referencing vectors instead of copying?
            return this;
        }

        public Path lineTo(double x, double y)
        {
            var curve = new LineCurve(currentPoint.clone(), new Vector2(x, y));
            curves.Add(curve);

            currentPoint.set(x, y);

            return this;
        }

        public Path quadraticCurveTo(double aCPx, double aCPy, double aX, double aY)
        {
            var curve = new QuadraticBezierCurve(
                currentPoint.clone(),
                new Vector2(aCPx, aCPy),
                new Vector2(aX, aY)
            );

            curves.Add(curve);

            currentPoint.set(aX, aY);

            return this;
        }

        public Path bezierCurveTo(double aCP1x, double aCP1y, double aCP2x, double aCP2y, double aX, double aY)
        {
            var curve = new CubicBezierCurve(
                currentPoint.clone(),
                new Vector2(aCP1x, aCP1y),
                new Vector2(aCP2x, aCP2y),
                new Vector2(aX, aY)
            );

            curves.Add(curve);

            currentPoint.set(aX, aY);

            return this;
        }

        public Path splineThru(IList<Vector2> pts)
        {
            var npts = new List<Vector2> { currentPoint.clone() };
            npts.AddRange(pts);

            var curve = new SplineCurve(npts);
            curves.Add(curve);

            currentPoint.copy(pts[pts.Count - 1]);

            return this;
        }

        public Path arc(double aX, double aY, double aRadius, double aStartAngle, double aEndAngle, bool aClockwise = false)
        {
            double x0 = currentPoint.x;
            double y0 = currentPoint.y;

            absarc(aX + x0, aY + y0, aRadius, aStartAngle, aEndAngle, aClockwise);

            return this;
        }

        public Path absarc(double aX, double aY, double aRadius, double aStartAngle, double aEndAngle, bool aClockwise = false)
        {
            absellipse(aX, aY, aRadius, aRadius, aStartAngle, aEndAngle, aClockwise);

            return this;
        }

        public Path ellipse(double aX, double aY, double xRadius, double yRadius, double aStartAngle, double aEndAngle, bool aClockwise = false, double aRotation = 0)
        {
            double x0 = currentPoint.x;
            double y0 = currentPoint.y;

            absellipse(aX + x0, aY + y0, xRadius, yRadius, aStartAngle, aEndAngle, aClockwise, aRotation);

            return this;
        }

        public Path absellipse(double aX, double aY, double xRadius, double yRadius, double aStartAngle, double aEndAngle, bool aClockwise = false, double aRotation = 0)
        {
            var curve = new EllipseCurve(aX, aY, xRadius, yRadius, aStartAngle, aEndAngle, aClockwise, aRotation);

            if (curves.Count > 0)
            {
                // if a previous curve is present, attempt to join
                var firstPoint = curve.getPoint(0);

                if (!firstPoint.equals(currentPoint))
                {
                    lineTo(firstPoint.x, firstPoint.y);
                }
            }

            curves.Add(curve);

            var lastPoint = curve.getPoint(1);
            currentPoint.copy(lastPoint);

            return this;
        }

        public new Path closePath() { base.closePath(); return this; }

        public override Curve<Vector2> clone() { var p = new Path(); p.copyCurves(this); p.currentPoint.copy(currentPoint); return p; }
    }

    /// <summary>What Shape.extractPoints returns: the outline and the outlines of the holes.</summary>
    public class ShapePoints
    {
        public List<Vector2> shape;
        public List<List<Vector2>> holes;
    }

    /// <summary>A 2D outline with holes, the input of ExtrudeGeometry.</summary>
    public class Shape : Path
    {
        public string uuid = MathUtils.generateUUID();
        public List<Path> holes = new List<Path>();

        public Shape(IEnumerable<Vector2> points = null) : base(points)
        {
            type = "Shape";
        }

        public List<List<Vector2>> getPointsHoles(double divisions = 12)
        {
            var holesPts = new List<List<Vector2>>();

            for (int i = 0, l = holes.Count; i < l; i++)
            {
                holesPts.Add(holes[i].getPoints(divisions));
            }

            return holesPts;
        }

        // get points of shape and holes (keypoints based on segments parameter)
        public ShapePoints extractPoints(double divisions = 12)
        {
            return new ShapePoints
            {
                shape = getPoints(divisions),
                holes = getPointsHoles(divisions)
            };
        }

        // the Path calls again, so that chains keep the Shape type (in JS they all return `this`)
        public new Shape closePath() { base.closePath(); return this; }
        public new Shape setFromPoints(IEnumerable<Vector2> pts) { base.setFromPoints(pts); return this; }
        public new Shape moveTo(double x, double y) { base.moveTo(x, y); return this; }
        public new Shape lineTo(double x, double y) { base.lineTo(x, y); return this; }
        public new Shape quadraticCurveTo(double aCPx, double aCPy, double aX, double aY) { base.quadraticCurveTo(aCPx, aCPy, aX, aY); return this; }
        public new Shape bezierCurveTo(double aCP1x, double aCP1y, double aCP2x, double aCP2y, double aX, double aY) { base.bezierCurveTo(aCP1x, aCP1y, aCP2x, aCP2y, aX, aY); return this; }
        public new Shape splineThru(IList<Vector2> pts) { base.splineThru(pts); return this; }
        public new Shape arc(double aX, double aY, double aRadius, double aStartAngle, double aEndAngle, bool aClockwise = false) { base.arc(aX, aY, aRadius, aStartAngle, aEndAngle, aClockwise); return this; }
        public new Shape absarc(double aX, double aY, double aRadius, double aStartAngle, double aEndAngle, bool aClockwise = false) { base.absarc(aX, aY, aRadius, aStartAngle, aEndAngle, aClockwise); return this; }
        public new Shape ellipse(double aX, double aY, double xRadius, double yRadius, double aStartAngle, double aEndAngle, bool aClockwise = false, double aRotation = 0) { base.ellipse(aX, aY, xRadius, yRadius, aStartAngle, aEndAngle, aClockwise, aRotation); return this; }
        public new Shape absellipse(double aX, double aY, double xRadius, double yRadius, double aStartAngle, double aEndAngle, bool aClockwise = false, double aRotation = 0) { base.absellipse(aX, aY, xRadius, yRadius, aStartAngle, aEndAngle, aClockwise, aRotation); return this; }

        public override Curve<Vector2> clone()
        {
            var s = new Shape(); s.copyCurves(this); s.currentPoint.copy(currentPoint);
            for (int i = 0, l = holes.Count; i < l; i++) s.holes.Add((Path)holes[i].clone());
            return s;
        }
    }
}
