// A C# copy of the three.js math types the game uses (r180 behaviour, doubles like JS numbers).
// Pure C#: nothing from UnityEngine in this file.
using System;
using SM = System.Math;

public static partial class THREE
{
    public static class MathUtils
    {
        public const double DEG2RAD = SM.PI / 180.0;
        public const double RAD2DEG = 180.0 / SM.PI;
        public static double clamp(double v, double min, double max) { return SM.Max(min, SM.Min(max, v)); } // three.js form: gives min when min > max
        public static double lerp(double x, double y, double t) { return (1 - t) * x + t * y; }
        public static double degToRad(double d) { return d * DEG2RAD; }
        public static double radToDeg(double r) { return r * RAD2DEG; }
        public static double euclideanModulo(double n, double m) { return ((n % m) + m) % m; }
        public static double smoothstep(double x, double min, double max)
        {
            if (x <= min) return 0; if (x >= max) return 1;
            x = (x - min) / (max - min); return x * x * (3 - 2 * x);
        }
        public static double randFloat(double low, double high) { return low + Embervale.Math.random() * (high - low); }
        public static double randFloatSpread(double range) { return range * (0.5 - Embervale.Math.random()); }
        static int uuidN = 1;
        public static string generateUUID() { return "u" + (uuidN++); }
    }

    public class Vector2
    {
        public double x, y;
        public Vector2() { }
        public Vector2(double x, double y) { this.x = x; this.y = y; }
        public double width { get { return x; } set { x = value; } }
        public double height { get { return y; } set { y = value; } }
        public Vector2 set(double x, double y) { this.x = x; this.y = y; return this; }
        public Vector2 setScalar(double s) { x = y = s; return this; }
        public Vector2 copy(Vector2 v) { x = v.x; y = v.y; return this; }
        public Vector2 clone() { return new Vector2(x, y); }
        public Vector2 add(Vector2 v) { x += v.x; y += v.y; return this; }
        public Vector2 sub(Vector2 v) { x -= v.x; y -= v.y; return this; }
        public Vector2 subVectors(Vector2 a, Vector2 b) { x = a.x - b.x; y = a.y - b.y; return this; }
        public Vector2 addVectors(Vector2 a, Vector2 b) { x = a.x + b.x; y = a.y + b.y; return this; }
        public Vector2 addScaledVector(Vector2 v, double s) { x += v.x * s; y += v.y * s; return this; }
        public Vector2 multiplyScalar(double s) { x *= s; y *= s; return this; }
        public Vector2 divideScalar(double s) { return multiplyScalar(1 / s); }
        public Vector2 negate() { x = -x; y = -y; return this; }
        public double dot(Vector2 v) { return x * v.x + y * v.y; }
        public double cross(Vector2 v) { return x * v.y - y * v.x; }
        public double lengthSq() { return x * x + y * y; }
        public double length() { return SM.Sqrt(x * x + y * y); }
        public Vector2 normalize() { double l = length(); return divideScalar(l == 0 ? 1 : l); }
        public double angle() { return SM.Atan2(-y, -x) + SM.PI; }
        public double distanceTo(Vector2 v) { return SM.Sqrt(distanceToSquared(v)); }
        public double distanceToSquared(Vector2 v) { double dx = x - v.x, dy = y - v.y; return dx * dx + dy * dy; }
        public Vector2 lerp(Vector2 v, double a) { x += (v.x - x) * a; y += (v.y - y) * a; return this; }
        public Vector2 rotateAround(Vector2 center, double angle)
        {
            double c = SM.Cos(angle), s = SM.Sin(angle), px = x - center.x, py = y - center.y;
            x = px * c - py * s + center.x; y = px * s + py * c + center.y; return this;
        }
        public bool equals(Vector2 v) { return v.x == x && v.y == y; }
        public Vector2 fromArray(double[] a, int o = 0) { x = a[o]; y = a[o + 1]; return this; }
        public double[] toArray() { return new[] { x, y }; }
        public Vector2 fromBufferAttribute(BufferAttribute a, int i) { x = a.getX(i); y = a.getY(i); return this; }
        public override string ToString() { return "(" + x + ", " + y + ")"; }
    }

    public class Vector3
    {
        public double x, y, z;
        public Vector3() { }
        public Vector3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }

        /// <summary>v["x"] like JS v[axis].</summary>
        public double this[string axis]
        {
            get { return axis == "x" ? x : axis == "y" ? y : z; }
            set { if (axis == "x") x = value; else if (axis == "y") y = value; else z = value; }
        }
        public double getComponent(int i) { return i == 0 ? x : i == 1 ? y : z; }
        public Vector3 setComponent(int i, double v) { if (i == 0) x = v; else if (i == 1) y = v; else z = v; return this; }

        public Vector3 set(double x, double y, double z) { this.x = x; this.y = y; this.z = z; return this; }
        public Vector3 setScalar(double s) { x = y = z = s; return this; }
        public Vector3 setX(double v) { x = v; return this; }
        public Vector3 setY(double v) { y = v; return this; }
        public Vector3 setZ(double v) { z = v; return this; }
        public Vector3 copy(Vector3 v) { x = v.x; y = v.y; z = v.z; return this; }
        public Vector3 clone() { return new Vector3(x, y, z); }
        public Vector3 add(Vector3 v) { x += v.x; y += v.y; z += v.z; return this; }
        public Vector3 addScalar(double s) { x += s; y += s; z += s; return this; }
        public Vector3 addVectors(Vector3 a, Vector3 b) { x = a.x + b.x; y = a.y + b.y; z = a.z + b.z; return this; }
        public Vector3 addScaledVector(Vector3 v, double s) { x += v.x * s; y += v.y * s; z += v.z * s; return this; }
        public Vector3 sub(Vector3 v) { x -= v.x; y -= v.y; z -= v.z; return this; }
        public Vector3 subScalar(double s) { x -= s; y -= s; z -= s; return this; }
        public Vector3 subVectors(Vector3 a, Vector3 b) { x = a.x - b.x; y = a.y - b.y; z = a.z - b.z; return this; }
        public Vector3 multiply(Vector3 v) { x *= v.x; y *= v.y; z *= v.z; return this; }
        public Vector3 multiplyScalar(double s) { x *= s; y *= s; z *= s; return this; }
        public Vector3 multiplyVectors(Vector3 a, Vector3 b) { x = a.x * b.x; y = a.y * b.y; z = a.z * b.z; return this; }
        public Vector3 divide(Vector3 v) { x /= v.x; y /= v.y; z /= v.z; return this; }
        public Vector3 divideScalar(double s) { return multiplyScalar(1 / s); }
        public Vector3 negate() { x = -x; y = -y; z = -z; return this; }
        public Vector3 min(Vector3 v) { x = SM.Min(x, v.x); y = SM.Min(y, v.y); z = SM.Min(z, v.z); return this; }
        public Vector3 max(Vector3 v) { x = SM.Max(x, v.x); y = SM.Max(y, v.y); z = SM.Max(z, v.z); return this; }
        public Vector3 clamp(Vector3 lo, Vector3 hi)
        {
            x = MathUtils.clamp(x, lo.x, hi.x); y = MathUtils.clamp(y, lo.y, hi.y); z = MathUtils.clamp(z, lo.z, hi.z); return this;
        }
        public Vector3 clampLength(double lo, double hi) { double l = length(); return divideScalar(l == 0 ? 1 : l).multiplyScalar(MathUtils.clamp(l, lo, hi)); }
        public Vector3 floor() { x = SM.Floor(x); y = SM.Floor(y); z = SM.Floor(z); return this; }
        public double dot(Vector3 v) { return x * v.x + y * v.y + z * v.z; }
        public double lengthSq() { return x * x + y * y + z * z; }
        public double length() { return SM.Sqrt(x * x + y * y + z * z); }
        public Vector3 normalize() { double l = length(); return divideScalar(l == 0 ? 1 : l); }
        public Vector3 setLength(double l) { return normalize().multiplyScalar(l); }
        public Vector3 lerp(Vector3 v, double a) { x += (v.x - x) * a; y += (v.y - y) * a; z += (v.z - z) * a; return this; }
        public Vector3 lerpVectors(Vector3 a, Vector3 b, double t) { x = a.x + (b.x - a.x) * t; y = a.y + (b.y - a.y) * t; z = a.z + (b.z - a.z) * t; return this; }
        public Vector3 cross(Vector3 v) { return crossVectors(this, v); }
        public Vector3 crossVectors(Vector3 a, Vector3 b)
        {
            double ax = a.x, ay = a.y, az = a.z, bx = b.x, by = b.y, bz = b.z;
            x = ay * bz - az * by; y = az * bx - ax * bz; z = ax * by - ay * bx; return this;
        }
        public Vector3 projectOnVector(Vector3 v)
        {
            double d = v.lengthSq(); if (d == 0) return set(0, 0, 0);
            double s = v.dot(this) / d; return copy(v).multiplyScalar(s);
        }
        public Vector3 projectOnPlane(Vector3 planeNormal) { var t = new Vector3().copy(this).projectOnVector(planeNormal); return sub(t); }
        public Vector3 reflect(Vector3 normal) { var t = new Vector3().copy(normal).multiplyScalar(2 * dot(normal)); return sub(t); }
        public double angleTo(Vector3 v)
        {
            double d = SM.Sqrt(lengthSq() * v.lengthSq()); if (d == 0) return SM.PI / 2;
            return SM.Acos(MathUtils.clamp(dot(v) / d, -1, 1));
        }
        public double distanceTo(Vector3 v) { return SM.Sqrt(distanceToSquared(v)); }
        public double distanceToSquared(Vector3 v) { double dx = x - v.x, dy = y - v.y, dz = z - v.z; return dx * dx + dy * dy + dz * dz; }
        public double manhattanLength() { return SM.Abs(x) + SM.Abs(y) + SM.Abs(z); }

        public Vector3 applyMatrix3(Matrix3 m)
        {
            double x = this.x, y = this.y, z = this.z; var e = m.elements;
            this.x = e[0] * x + e[3] * y + e[6] * z; this.y = e[1] * x + e[4] * y + e[7] * z; this.z = e[2] * x + e[5] * y + e[8] * z; return this;
        }
        public Vector3 applyNormalMatrix(Matrix3 m) { return applyMatrix3(m).normalize(); }
        public Vector3 applyMatrix4(Matrix4 m)
        {
            double x = this.x, y = this.y, z = this.z; var e = m.elements;
            double w = 1 / (e[3] * x + e[7] * y + e[11] * z + e[15]);
            this.x = (e[0] * x + e[4] * y + e[8] * z + e[12]) * w;
            this.y = (e[1] * x + e[5] * y + e[9] * z + e[13]) * w;
            this.z = (e[2] * x + e[6] * y + e[10] * z + e[14]) * w;
            return this;
        }
        public Vector3 applyQuaternion(Quaternion q)
        {
            double vx = x, vy = y, vz = z, qx = q.x, qy = q.y, qz = q.z, qw = q.w;
            double tx = 2 * (qy * vz - qz * vy), ty = 2 * (qz * vx - qx * vz), tz = 2 * (qx * vy - qy * vx);
            x = vx + qw * tx + qy * tz - qz * ty; y = vy + qw * ty + qz * tx - qx * tz; z = vz + qw * tz + qx * ty - qy * tx;
            return this;
        }
        public Vector3 applyEuler(Euler e) { return applyQuaternion(new Quaternion().setFromEuler(e)); }
        public Vector3 applyAxisAngle(Vector3 axis, double angle) { return applyQuaternion(new Quaternion().setFromAxisAngle(axis, angle)); }
        /// <summary>Rotate (and scale) as a direction, then normalize. Ignores translation.</summary>
        public Vector3 transformDirection(Matrix4 m)
        {
            double x = this.x, y = this.y, z = this.z; var e = m.elements;
            this.x = e[0] * x + e[4] * y + e[8] * z; this.y = e[1] * x + e[5] * y + e[9] * z; this.z = e[2] * x + e[6] * y + e[10] * z;
            return normalize();
        }
        public Vector3 project(Camera camera) { return applyMatrix4(camera.matrixWorldInverse).applyMatrix4(camera.projectionMatrix); }
        public Vector3 unproject(Camera camera) { return applyMatrix4(camera.projectionMatrixInverse).applyMatrix4(camera.matrixWorld); }
        public Vector3 setFromMatrixPosition(Matrix4 m) { var e = m.elements; x = e[12]; y = e[13]; z = e[14]; return this; }
        public Vector3 setFromMatrixScale(Matrix4 m)
        {
            double sx = setFromMatrixColumn(m, 0).length(), sy = setFromMatrixColumn(m, 1).length(), sz = setFromMatrixColumn(m, 2).length();
            x = sx; y = sy; z = sz; return this;
        }
        public Vector3 setFromMatrixColumn(Matrix4 m, int index) { return fromArray(m.elements, index * 4); }
        public Vector3 setFromMatrix3Column(Matrix3 m, int index) { return fromArray(m.elements, index * 3); }
        public Vector3 setFromSphericalCoords(double radius, double phi, double theta)
        {
            double s = SM.Sin(phi) * radius; x = s * SM.Sin(theta); y = SM.Cos(phi) * radius; z = s * SM.Cos(theta); return this;
        }
        public Vector3 setFromEuler(Euler e) { x = e.x; y = e.y; z = e.z; return this; }
        public bool equals(Vector3 v) { return v.x == x && v.y == y && v.z == z; }
        public Vector3 fromArray(double[] a, int o = 0) { x = a[o]; y = a[o + 1]; z = a[o + 2]; return this; }
        public Vector3 fromArray(System.Collections.Generic.IList<double> a, int o = 0) { x = a[o]; y = a[o + 1]; z = a[o + 2]; return this; }
        public double[] toArray() { return new[] { x, y, z }; }
        public double[] toArray(double[] a, int o = 0) { a[o] = x; a[o + 1] = y; a[o + 2] = z; return a; }
        public Vector3 fromBufferAttribute(BufferAttribute a, int i) { x = a.getX(i); y = a.getY(i); z = a.getZ(i); return this; }
        public Vector3 random() { x = Embervale.Math.random(); y = Embervale.Math.random(); z = Embervale.Math.random(); return this; }
        public override string ToString() { return "(" + x + ", " + y + ", " + z + ")"; }
    }

    public class Vector4
    {
        public double x, y, z, w = 1;
        public Vector4() { }
        public Vector4(double x, double y, double z, double w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public Vector4 set(double x, double y, double z, double w) { this.x = x; this.y = y; this.z = z; this.w = w; return this; }
        public Vector4 copy(Vector4 v) { x = v.x; y = v.y; z = v.z; w = v.w; return this; }
        public Vector4 clone() { return new Vector4(x, y, z, w); }
        public Vector4 multiplyScalar(double s) { x *= s; y *= s; z *= s; w *= s; return this; }
        public Vector4 applyMatrix4(Matrix4 m)
        {
            double x = this.x, y = this.y, z = this.z, w = this.w; var e = m.elements;
            this.x = e[0] * x + e[4] * y + e[8] * z + e[12] * w; this.y = e[1] * x + e[5] * y + e[9] * z + e[13] * w;
            this.z = e[2] * x + e[6] * y + e[10] * z + e[14] * w; this.w = e[3] * x + e[7] * y + e[11] * z + e[15] * w; return this;
        }
        public Vector4 fromBufferAttribute(BufferAttribute a, int i) { x = a.getX(i); y = a.getY(i); z = a.getZ(i); w = a.getW(i); return this; }
    }

    public class Quaternion
    {
        double _x, _y, _z, _w = 1;
        internal Action _onChange;
        public Quaternion() { }
        public Quaternion(double x, double y, double z, double w) { _x = x; _y = y; _z = z; _w = w; }
        public double x { get { return _x; } set { _x = value; changed(); } }
        public double y { get { return _y; } set { _y = value; changed(); } }
        public double z { get { return _z; } set { _z = value; changed(); } }
        public double w { get { return _w; } set { _w = value; changed(); } }
        void changed() { if (_onChange != null) _onChange(); }

        public Quaternion set(double x, double y, double z, double w) { _x = x; _y = y; _z = z; _w = w; changed(); return this; }
        public Quaternion clone() { return new Quaternion(_x, _y, _z, _w); }
        public Quaternion copy(Quaternion q) { _x = q._x; _y = q._y; _z = q._z; _w = q._w; changed(); return this; }
        public Quaternion identity() { return set(0, 0, 0, 1); }
        public Quaternion setFromEuler(Euler e, bool update = true)
        {
            double x = e.x, y = e.y, z = e.z;
            double c1 = SM.Cos(x / 2), c2 = SM.Cos(y / 2), c3 = SM.Cos(z / 2), s1 = SM.Sin(x / 2), s2 = SM.Sin(y / 2), s3 = SM.Sin(z / 2);
            switch (e.order)
            {
                case "XYZ": _x = s1 * c2 * c3 + c1 * s2 * s3; _y = c1 * s2 * c3 - s1 * c2 * s3; _z = c1 * c2 * s3 + s1 * s2 * c3; _w = c1 * c2 * c3 - s1 * s2 * s3; break;
                case "YXZ": _x = s1 * c2 * c3 + c1 * s2 * s3; _y = c1 * s2 * c3 - s1 * c2 * s3; _z = c1 * c2 * s3 - s1 * s2 * c3; _w = c1 * c2 * c3 + s1 * s2 * s3; break;
                case "ZXY": _x = s1 * c2 * c3 - c1 * s2 * s3; _y = c1 * s2 * c3 + s1 * c2 * s3; _z = c1 * c2 * s3 + s1 * s2 * c3; _w = c1 * c2 * c3 - s1 * s2 * s3; break;
                case "ZYX": _x = s1 * c2 * c3 - c1 * s2 * s3; _y = c1 * s2 * c3 + s1 * c2 * s3; _z = c1 * c2 * s3 - s1 * s2 * c3; _w = c1 * c2 * c3 + s1 * s2 * s3; break;
                case "YZX": _x = s1 * c2 * c3 + c1 * s2 * s3; _y = c1 * s2 * c3 + s1 * c2 * s3; _z = c1 * c2 * s3 - s1 * s2 * c3; _w = c1 * c2 * c3 - s1 * s2 * s3; break;
                case "XZY": _x = s1 * c2 * c3 - c1 * s2 * s3; _y = c1 * s2 * c3 - s1 * c2 * s3; _z = c1 * c2 * s3 + s1 * s2 * c3; _w = c1 * c2 * c3 + s1 * s2 * s3; break;
                default: throw new ArgumentException("Unknown Euler order " + e.order);
            }
            if (update) changed();
            return this;
        }
        public Quaternion setFromAxisAngle(Vector3 axis, double angle)
        {
            double h = angle / 2, s = SM.Sin(h);
            _x = axis.x * s; _y = axis.y * s; _z = axis.z * s; _w = SM.Cos(h); changed(); return this;
        }
        public Quaternion setFromRotationMatrix(Matrix4 m)
        {
            var te = m.elements;
            double m11 = te[0], m12 = te[4], m13 = te[8], m21 = te[1], m22 = te[5], m23 = te[9], m31 = te[2], m32 = te[6], m33 = te[10];
            double trace = m11 + m22 + m33;
            if (trace > 0) { double s = 0.5 / SM.Sqrt(trace + 1.0); _w = 0.25 / s; _x = (m32 - m23) * s; _y = (m13 - m31) * s; _z = (m21 - m12) * s; }
            else if (m11 > m22 && m11 > m33) { double s = 2.0 * SM.Sqrt(1.0 + m11 - m22 - m33); _w = (m32 - m23) / s; _x = 0.25 * s; _y = (m12 + m21) / s; _z = (m13 + m31) / s; }
            else if (m22 > m33) { double s = 2.0 * SM.Sqrt(1.0 + m22 - m11 - m33); _w = (m13 - m31) / s; _x = (m12 + m21) / s; _y = 0.25 * s; _z = (m23 + m32) / s; }
            else { double s = 2.0 * SM.Sqrt(1.0 + m33 - m11 - m22); _w = (m21 - m12) / s; _x = (m13 + m31) / s; _y = (m23 + m32) / s; _z = 0.25 * s; }
            changed(); return this;
        }
        /// <summary>The rotation that turns unit vector `from` onto unit vector `to`.</summary>
        public Quaternion setFromUnitVectors(Vector3 from, Vector3 to)
        {
            double r = from.dot(to) + 1;
            if (r < 1e-8)
            {
                r = 0;
                if (SM.Abs(from.x) > SM.Abs(from.z)) { _x = -from.y; _y = from.x; _z = 0; _w = r; }
                else { _x = 0; _y = -from.z; _z = from.y; _w = r; }
            }
            else { _x = from.y * to.z - from.z * to.y; _y = from.z * to.x - from.x * to.z; _z = from.x * to.y - from.y * to.x; _w = r; }
            return normalize();
        }
        public double angleTo(Quaternion q) { return 2 * SM.Acos(SM.Abs(MathUtils.clamp(dot(q), -1, 1))); }
        public Quaternion rotateTowards(Quaternion q, double step)
        {
            double a = angleTo(q); if (a == 0) return this;
            return slerp(q, SM.Min(1, step / a));
        }
        public Quaternion invert() { return conjugate(); }
        public Quaternion conjugate() { _x *= -1; _y *= -1; _z *= -1; changed(); return this; }
        public double dot(Quaternion v) { return _x * v._x + _y * v._y + _z * v._z + _w * v._w; }
        public double lengthSq() { return _x * _x + _y * _y + _z * _z + _w * _w; }
        public double length() { return SM.Sqrt(lengthSq()); }
        public Quaternion normalize()
        {
            double l = length();
            if (l == 0) { _x = 0; _y = 0; _z = 0; _w = 1; } else { l = 1 / l; _x *= l; _y *= l; _z *= l; _w *= l; }
            changed(); return this;
        }
        public Quaternion multiply(Quaternion q) { return multiplyQuaternions(this, q); }
        public Quaternion premultiply(Quaternion q) { return multiplyQuaternions(q, this); }
        public Quaternion multiplyQuaternions(Quaternion a, Quaternion b)
        {
            double qax = a._x, qay = a._y, qaz = a._z, qaw = a._w, qbx = b._x, qby = b._y, qbz = b._z, qbw = b._w;
            _x = qax * qbw + qaw * qbx + qay * qbz - qaz * qby;
            _y = qay * qbw + qaw * qby + qaz * qbx - qax * qbz;
            _z = qaz * qbw + qaw * qbz + qax * qby - qay * qbx;
            _w = qaw * qbw - qax * qbx - qay * qby - qaz * qbz;
            changed(); return this;
        }
        public Quaternion slerp(Quaternion qb, double t)
        {
            if (t == 0) return this;
            if (t == 1) return copy(qb);
            double x = _x, y = _y, z = _z, w = _w;
            double cosHalfTheta = w * qb._w + x * qb._x + y * qb._y + z * qb._z;
            if (cosHalfTheta < 0) { _w = -qb._w; _x = -qb._x; _y = -qb._y; _z = -qb._z; cosHalfTheta = -cosHalfTheta; }
            else { _w = qb._w; _x = qb._x; _y = qb._y; _z = qb._z; }
            if (cosHalfTheta >= 1.0) { _w = w; _x = x; _y = y; _z = z; return this; }
            double sqrSinHalfTheta = 1.0 - cosHalfTheta * cosHalfTheta;
            if (sqrSinHalfTheta <= 2.220446049250313e-16 /* Number.EPSILON */)
            {
                double s = 1 - t;
                _w = s * w + t * _w; _x = s * x + t * _x; _y = s * y + t * _y; _z = s * z + t * _z;
                return normalize();
            }
            double sinHalfTheta = SM.Sqrt(sqrSinHalfTheta), halfTheta = SM.Atan2(sinHalfTheta, cosHalfTheta);
            double ratioA = SM.Sin((1 - t) * halfTheta) / sinHalfTheta, ratioB = SM.Sin(t * halfTheta) / sinHalfTheta;
            _w = w * ratioA + _w * ratioB; _x = x * ratioA + _x * ratioB; _y = y * ratioA + _y * ratioB; _z = z * ratioA + _z * ratioB;
            changed(); return this;
        }
        public Quaternion slerpQuaternions(Quaternion qa, Quaternion qb, double t) { return copy(qa).slerp(qb, t); }
        public bool equals(Quaternion q) { return q._x == _x && q._y == _y && q._z == _z && q._w == _w; }
        public Quaternion fromArray(double[] a, int o = 0) { _x = a[o]; _y = a[o + 1]; _z = a[o + 2]; _w = a[o + 3]; changed(); return this; }
        public double[] toArray() { return new[] { _x, _y, _z, _w }; }
        public double[] toArray(double[] a, int o = 0) { a[o] = _x; a[o + 1] = _y; a[o + 2] = _z; a[o + 3] = _w; return a; }
        public Quaternion fromBufferAttribute(BufferAttribute a, int i) { _x = a.getX(i); _y = a.getY(i); _z = a.getZ(i); _w = a.getW(i); changed(); return this; }
        /// <summary>three.js Quaternion.slerpFlat: slerp between two quaternions stored in flat arrays.</summary>
        public static void slerpFlat(double[] dst, int dstOffset, double[] src0, int srcOffset0, double[] src1, int srcOffset1, double t)
        {
            double x0 = src0[srcOffset0], y0 = src0[srcOffset0 + 1], z0 = src0[srcOffset0 + 2], w0 = src0[srcOffset0 + 3];
            double x1 = src1[srcOffset1], y1 = src1[srcOffset1 + 1], z1 = src1[srcOffset1 + 2], w1 = src1[srcOffset1 + 3];
            if (t == 0) { dst[dstOffset] = x0; dst[dstOffset + 1] = y0; dst[dstOffset + 2] = z0; dst[dstOffset + 3] = w0; return; }
            if (t == 1) { dst[dstOffset] = x1; dst[dstOffset + 1] = y1; dst[dstOffset + 2] = z1; dst[dstOffset + 3] = w1; return; }
            if (w0 != w1 || x0 != x1 || y0 != y1 || z0 != z1)
            {
                double s = 1 - t, cos = x0 * x1 + y0 * y1 + z0 * z1 + w0 * w1, dir = cos >= 0 ? 1 : -1, sqrSin = 1 - cos * cos;
                if (sqrSin > 2.220446049250313e-16 /* Number.EPSILON */)
                {
                    double sin = SM.Sqrt(sqrSin), len = SM.Atan2(sin, cos * dir);
                    s = SM.Sin(s * len) / sin; t = SM.Sin(t * len) / sin;
                }
                double tDir = t * dir;
                x0 = x0 * s + x1 * tDir; y0 = y0 * s + y1 * tDir; z0 = z0 * s + z1 * tDir; w0 = w0 * s + w1 * tDir;
                if (s == 1 - t) { double f = 1 / SM.Sqrt(x0 * x0 + y0 * y0 + z0 * z0 + w0 * w0); x0 *= f; y0 *= f; z0 *= f; w0 *= f; }
            }
            dst[dstOffset] = x0; dst[dstOffset + 1] = y0; dst[dstOffset + 2] = z0; dst[dstOffset + 3] = w0;
        }
        public override string ToString() { return "(" + _x + ", " + _y + ", " + _z + ", " + _w + ")"; }
    }

    public class Euler
    {
        double _x, _y, _z; string _order = "XYZ";
        internal Action _onChange;
        public Euler() { }
        public Euler(double x, double y, double z, string order = "XYZ") { _x = x; _y = y; _z = z; _order = order; }
        public double x { get { return _x; } set { _x = value; changed(); } }
        public double y { get { return _y; } set { _y = value; changed(); } }
        public double z { get { return _z; } set { _z = value; changed(); } }
        public string order { get { return _order; } set { _order = value; changed(); } }
        void changed() { if (_onChange != null) _onChange(); }
        public Euler set(double x, double y, double z, string order = null) { _x = x; _y = y; _z = z; if (order != null) _order = order; changed(); return this; }
        public Euler clone() { return new Euler(_x, _y, _z, _order); }
        public Euler copy(Euler e) { _x = e._x; _y = e._y; _z = e._z; _order = e._order; changed(); return this; }
        public Euler setFromRotationMatrix(Matrix4 m, string order = null, bool update = true)
        {
            var te = m.elements;
            double m11 = te[0], m12 = te[4], m13 = te[8], m21 = te[1], m22 = te[5], m23 = te[9], m31 = te[2], m32 = te[6], m33 = te[10];
            order = order ?? _order;
            switch (order)
            {
                case "XYZ":
                    _y = SM.Asin(MathUtils.clamp(m13, -1, 1));
                    if (SM.Abs(m13) < 0.9999999) { _x = SM.Atan2(-m23, m33); _z = SM.Atan2(-m12, m11); } else { _x = SM.Atan2(m32, m22); _z = 0; }
                    break;
                case "YXZ":
                    _x = SM.Asin(-MathUtils.clamp(m23, -1, 1));
                    if (SM.Abs(m23) < 0.9999999) { _y = SM.Atan2(m13, m33); _z = SM.Atan2(m21, m22); } else { _y = SM.Atan2(-m31, m11); _z = 0; }
                    break;
                case "ZXY":
                    _x = SM.Asin(MathUtils.clamp(m32, -1, 1));
                    if (SM.Abs(m32) < 0.9999999) { _y = SM.Atan2(-m31, m33); _z = SM.Atan2(-m12, m22); } else { _y = 0; _z = SM.Atan2(m21, m11); }
                    break;
                case "ZYX":
                    _y = SM.Asin(-MathUtils.clamp(m31, -1, 1));
                    if (SM.Abs(m31) < 0.9999999) { _x = SM.Atan2(m32, m33); _z = SM.Atan2(m21, m11); } else { _x = 0; _z = SM.Atan2(-m12, m22); }
                    break;
                case "YZX":
                    _z = SM.Asin(MathUtils.clamp(m21, -1, 1));
                    if (SM.Abs(m21) < 0.9999999) { _x = SM.Atan2(-m23, m22); _y = SM.Atan2(-m31, m11); } else { _x = 0; _y = SM.Atan2(m13, m33); }
                    break;
                case "XZY":
                    _z = SM.Asin(-MathUtils.clamp(m12, -1, 1));
                    if (SM.Abs(m12) < 0.9999999) { _x = SM.Atan2(m32, m22); _y = SM.Atan2(m13, m11); } else { _x = SM.Atan2(-m23, m33); _y = 0; }
                    break;
                default: throw new ArgumentException("Unknown Euler order " + order);
            }
            _order = order;
            if (update) changed();
            return this;
        }
        static readonly Matrix4 _m = new Matrix4();
        public Euler setFromQuaternion(Quaternion q, string order = null, bool update = true)
        {
            var m = new Matrix4().makeRotationFromQuaternion(q);
            return setFromRotationMatrix(m, order, update);
        }
        public Euler setFromVector3(Vector3 v, string order = null) { return set(v.x, v.y, v.z, order ?? _order); }
        public Euler reorder(string newOrder) { var q = new Quaternion().setFromEuler(this); return setFromQuaternion(q, newOrder); }
        public bool equals(Euler e) { return e._x == _x && e._y == _y && e._z == _z && e._order == _order; }
        public double[] toArray() { return new[] { _x, _y, _z }; }
        public override string ToString() { return "(" + _x + ", " + _y + ", " + _z + " " + _order + ")"; }
    }
}
