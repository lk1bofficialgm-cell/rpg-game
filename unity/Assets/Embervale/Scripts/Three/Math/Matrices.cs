// three.js Matrix3 / Matrix4 / Box3 / Sphere / Plane / Ray in C# (column-major `elements`, like three.js).
// Pure C#: nothing from UnityEngine in this file.
using System;
using SM = System.Math;

public static partial class THREE
{
    public class Matrix3
    {
        public double[] elements = { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
        public Matrix3() { }
        public Matrix3 set(double n11, double n12, double n13, double n21, double n22, double n23, double n31, double n32, double n33)
        {
            var te = elements;
            te[0] = n11; te[1] = n21; te[2] = n31; te[3] = n12; te[4] = n22; te[5] = n32; te[6] = n13; te[7] = n23; te[8] = n33;
            return this;
        }
        public Matrix3 identity() { return set(1, 0, 0, 0, 1, 0, 0, 0, 1); }
        public Matrix3 copy(Matrix3 m) { Array.Copy(m.elements, elements, 9); return this; }
        public Matrix3 clone() { return new Matrix3().copy(this); }
        public Matrix3 setFromMatrix4(Matrix4 m)
        {
            var me = m.elements;
            return set(me[0], me[4], me[8], me[1], me[5], me[9], me[2], me[6], me[10]);
        }
        public Matrix3 multiply(Matrix3 m) { return multiplyMatrices(this, m); }
        public Matrix3 premultiply(Matrix3 m) { return multiplyMatrices(m, this); }
        public Matrix3 multiplyMatrices(Matrix3 a, Matrix3 b)
        {
            var ae = a.elements; var be = b.elements; var te = elements;
            double a11 = ae[0], a12 = ae[3], a13 = ae[6], a21 = ae[1], a22 = ae[4], a23 = ae[7], a31 = ae[2], a32 = ae[5], a33 = ae[8];
            double b11 = be[0], b12 = be[3], b13 = be[6], b21 = be[1], b22 = be[4], b23 = be[7], b31 = be[2], b32 = be[5], b33 = be[8];
            te[0] = a11 * b11 + a12 * b21 + a13 * b31; te[3] = a11 * b12 + a12 * b22 + a13 * b32; te[6] = a11 * b13 + a12 * b23 + a13 * b33;
            te[1] = a21 * b11 + a22 * b21 + a23 * b31; te[4] = a21 * b12 + a22 * b22 + a23 * b32; te[7] = a21 * b13 + a22 * b23 + a23 * b33;
            te[2] = a31 * b11 + a32 * b21 + a33 * b31; te[5] = a31 * b12 + a32 * b22 + a33 * b32; te[8] = a31 * b13 + a32 * b23 + a33 * b33;
            return this;
        }
        public Matrix3 multiplyScalar(double s) { for (int i = 0; i < 9; i++) elements[i] *= s; return this; }
        public double determinant()
        {
            var te = elements;
            double a = te[0], b = te[1], c = te[2], d = te[3], e = te[4], f = te[5], g = te[6], h = te[7], i = te[8];
            return a * e * i - a * f * h - b * d * i + b * f * g + c * d * h - c * e * g;
        }
        public Matrix3 invert()
        {
            var te = elements;
            double n11 = te[0], n21 = te[1], n31 = te[2], n12 = te[3], n22 = te[4], n32 = te[5], n13 = te[6], n23 = te[7], n33 = te[8];
            double t11 = n33 * n22 - n32 * n23, t12 = n32 * n13 - n33 * n12, t13 = n23 * n12 - n22 * n13;
            double det = n11 * t11 + n21 * t12 + n31 * t13;
            if (det == 0) return set(0, 0, 0, 0, 0, 0, 0, 0, 0);
            double detInv = 1 / det;
            te[0] = t11 * detInv; te[1] = (n31 * n23 - n33 * n21) * detInv; te[2] = (n32 * n21 - n31 * n22) * detInv;
            te[3] = t12 * detInv; te[4] = (n33 * n11 - n31 * n13) * detInv; te[5] = (n31 * n12 - n32 * n11) * detInv;
            te[6] = t13 * detInv; te[7] = (n21 * n13 - n23 * n11) * detInv; te[8] = (n22 * n11 - n21 * n12) * detInv;
            return this;
        }
        public Matrix3 transpose()
        {
            var m = elements; double t;
            t = m[1]; m[1] = m[3]; m[3] = t; t = m[2]; m[2] = m[6]; m[6] = t; t = m[5]; m[5] = m[7]; m[7] = t;
            return this;
        }
        /// <summary>The matrix that transforms normals: inverse transpose of the upper 3x3 of `matrix4`.</summary>
        public Matrix3 getNormalMatrix(Matrix4 matrix4) { return setFromMatrix4(matrix4).invert().transpose(); }
        public Matrix3 fromArray(double[] a, int o = 0) { Array.Copy(a, o, elements, 0, 9); return this; }
        public double[] toArray() { return (double[])elements.Clone(); }
    }

    public class Matrix4
    {
        public double[] elements = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
        public Matrix4() { }
        /// <summary>Arguments are in row-major order (as written on paper), like three.js.</summary>
        public Matrix4 set(double n11, double n12, double n13, double n14, double n21, double n22, double n23, double n24,
            double n31, double n32, double n33, double n34, double n41, double n42, double n43, double n44)
        {
            var te = elements;
            te[0] = n11; te[4] = n12; te[8] = n13; te[12] = n14;
            te[1] = n21; te[5] = n22; te[9] = n23; te[13] = n24;
            te[2] = n31; te[6] = n32; te[10] = n33; te[14] = n34;
            te[3] = n41; te[7] = n42; te[11] = n43; te[15] = n44;
            return this;
        }
        public Matrix4 identity() { return set(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1); }
        public Matrix4 clone() { return new Matrix4().copy(this); }
        public Matrix4 copy(Matrix4 m) { Array.Copy(m.elements, elements, 16); return this; }
        public Matrix4 copyPosition(Matrix4 m) { elements[12] = m.elements[12]; elements[13] = m.elements[13]; elements[14] = m.elements[14]; return this; }
        public Matrix4 setFromMatrix3(Matrix3 m)
        {
            var me = m.elements;
            return set(me[0], me[3], me[6], 0, me[1], me[4], me[7], 0, me[2], me[5], me[8], 0, 0, 0, 0, 1);
        }
        public Matrix4 extractBasis(Vector3 xAxis, Vector3 yAxis, Vector3 zAxis)
        {
            xAxis.setFromMatrixColumn(this, 0); yAxis.setFromMatrixColumn(this, 1); zAxis.setFromMatrixColumn(this, 2); return this;
        }
        public Matrix4 makeBasis(Vector3 xAxis, Vector3 yAxis, Vector3 zAxis)
        {
            return set(xAxis.x, yAxis.x, zAxis.x, 0, xAxis.y, yAxis.y, zAxis.y, 0, xAxis.z, yAxis.z, zAxis.z, 0, 0, 0, 0, 1);
        }
        /// <summary>Copy the rotation part of `m` (scale removed).</summary>
        public Matrix4 extractRotation(Matrix4 m)
        {
            var te = elements; var me = m.elements; var v = new Vector3();
            double scaleX = 1 / v.setFromMatrixColumn(m, 0).length(), scaleY = 1 / v.setFromMatrixColumn(m, 1).length(), scaleZ = 1 / v.setFromMatrixColumn(m, 2).length();
            te[0] = me[0] * scaleX; te[1] = me[1] * scaleX; te[2] = me[2] * scaleX; te[3] = 0;
            te[4] = me[4] * scaleY; te[5] = me[5] * scaleY; te[6] = me[6] * scaleY; te[7] = 0;
            te[8] = me[8] * scaleZ; te[9] = me[9] * scaleZ; te[10] = me[10] * scaleZ; te[11] = 0;
            te[12] = 0; te[13] = 0; te[14] = 0; te[15] = 1;
            return this;
        }
        public Matrix4 makeRotationFromEuler(Euler euler)
        {
            var te = elements;
            double x = euler.x, y = euler.y, z = euler.z;
            double a = SM.Cos(x), b = SM.Sin(x), c = SM.Cos(y), d = SM.Sin(y), e = SM.Cos(z), f = SM.Sin(z);
            if (euler.order == "XYZ")
            {
                double ae = a * e, af = a * f, be = b * e, bf = b * f;
                te[0] = c * e; te[4] = -c * f; te[8] = d;
                te[1] = af + be * d; te[5] = ae - bf * d; te[9] = -b * c;
                te[2] = bf - ae * d; te[6] = be + af * d; te[10] = a * c;
            }
            else if (euler.order == "YXZ")
            {
                double ce = c * e, cf = c * f, de = d * e, df = d * f;
                te[0] = ce + df * b; te[4] = de * b - cf; te[8] = a * d;
                te[1] = a * f; te[5] = a * e; te[9] = -b;
                te[2] = cf * b - de; te[6] = df + ce * b; te[10] = a * c;
            }
            else if (euler.order == "ZXY")
            {
                double ce = c * e, cf = c * f, de = d * e, df = d * f;
                te[0] = ce - df * b; te[4] = -a * f; te[8] = de + cf * b;
                te[1] = cf + de * b; te[5] = a * e; te[9] = df - ce * b;
                te[2] = -a * d; te[6] = b; te[10] = a * c;
            }
            else if (euler.order == "ZYX")
            {
                double ae = a * e, af = a * f, be = b * e, bf = b * f;
                te[0] = c * e; te[4] = be * d - af; te[8] = ae * d + bf;
                te[1] = c * f; te[5] = bf * d + ae; te[9] = af * d - be;
                te[2] = -d; te[6] = b * c; te[10] = a * c;
            }
            else if (euler.order == "YZX")
            {
                double ac = a * c, ad = a * d, bc = b * c, bd = b * d;
                te[0] = c * e; te[4] = bd - ac * f; te[8] = bc * f + ad;
                te[1] = f; te[5] = a * e; te[9] = -b * e;
                te[2] = -d * e; te[6] = ad * f + bc; te[10] = ac - bd * f;
            }
            else if (euler.order == "XZY")
            {
                double ac = a * c, ad = a * d, bc = b * c, bd = b * d;
                te[0] = c * e; te[4] = -f; te[8] = d * e;
                te[1] = ac * f + bd; te[5] = a * e; te[9] = ad * f - bc;
                te[2] = bc * f - ad; te[6] = b * e; te[10] = bd * f + ac;
            }
            te[3] = 0; te[7] = 0; te[11] = 0; te[12] = 0; te[13] = 0; te[14] = 0; te[15] = 1;
            return this;
        }
        static readonly Vector3 _zero = new Vector3(0, 0, 0), _one = new Vector3(1, 1, 1);
        public Matrix4 makeRotationFromQuaternion(Quaternion q) { return compose(_zero, q, _one); }
        /// <summary>Rotation that looks from `eye` toward `target` (the matrix's -Z axis points at the target, like three.js).</summary>
        public Matrix4 lookAt(Vector3 eye, Vector3 target, Vector3 up)
        {
            var te = elements;
            var _z = new Vector3().subVectors(eye, target);
            if (_z.lengthSq() == 0) _z.z = 1;
            _z.normalize();
            var _x = new Vector3().crossVectors(up, _z);
            if (_x.lengthSq() == 0)
            {
                if (SM.Abs(up.z) == 1) _z.x += 0.0001; else _z.z += 0.0001;
                _z.normalize();
                _x.crossVectors(up, _z);
            }
            _x.normalize();
            var _y = new Vector3().crossVectors(_z, _x);
            te[0] = _x.x; te[4] = _y.x; te[8] = _z.x;
            te[1] = _x.y; te[5] = _y.y; te[9] = _z.y;
            te[2] = _x.z; te[6] = _y.z; te[10] = _z.z;
            return this;
        }
        public Matrix4 multiply(Matrix4 m) { return multiplyMatrices(this, m); }
        public Matrix4 premultiply(Matrix4 m) { return multiplyMatrices(m, this); }
        public Matrix4 multiplyMatrices(Matrix4 a, Matrix4 b)
        {
            var ae = a.elements; var be = b.elements; var te = elements;
            double a11 = ae[0], a12 = ae[4], a13 = ae[8], a14 = ae[12], a21 = ae[1], a22 = ae[5], a23 = ae[9], a24 = ae[13];
            double a31 = ae[2], a32 = ae[6], a33 = ae[10], a34 = ae[14], a41 = ae[3], a42 = ae[7], a43 = ae[11], a44 = ae[15];
            double b11 = be[0], b12 = be[4], b13 = be[8], b14 = be[12], b21 = be[1], b22 = be[5], b23 = be[9], b24 = be[13];
            double b31 = be[2], b32 = be[6], b33 = be[10], b34 = be[14], b41 = be[3], b42 = be[7], b43 = be[11], b44 = be[15];
            te[0] = a11 * b11 + a12 * b21 + a13 * b31 + a14 * b41; te[4] = a11 * b12 + a12 * b22 + a13 * b32 + a14 * b42;
            te[8] = a11 * b13 + a12 * b23 + a13 * b33 + a14 * b43; te[12] = a11 * b14 + a12 * b24 + a13 * b34 + a14 * b44;
            te[1] = a21 * b11 + a22 * b21 + a23 * b31 + a24 * b41; te[5] = a21 * b12 + a22 * b22 + a23 * b32 + a24 * b42;
            te[9] = a21 * b13 + a22 * b23 + a23 * b33 + a24 * b43; te[13] = a21 * b14 + a22 * b24 + a23 * b34 + a24 * b44;
            te[2] = a31 * b11 + a32 * b21 + a33 * b31 + a34 * b41; te[6] = a31 * b12 + a32 * b22 + a33 * b32 + a34 * b42;
            te[10] = a31 * b13 + a32 * b23 + a33 * b33 + a34 * b43; te[14] = a31 * b14 + a32 * b24 + a33 * b34 + a34 * b44;
            te[3] = a41 * b11 + a42 * b21 + a43 * b31 + a44 * b41; te[7] = a41 * b12 + a42 * b22 + a43 * b32 + a44 * b42;
            te[11] = a41 * b13 + a42 * b23 + a43 * b33 + a44 * b43; te[15] = a41 * b14 + a42 * b24 + a43 * b34 + a44 * b44;
            return this;
        }
        public Matrix4 multiplyScalar(double s) { for (int i = 0; i < 16; i++) elements[i] *= s; return this; }
        public double determinant()
        {
            var te = elements;
            double n11 = te[0], n12 = te[4], n13 = te[8], n14 = te[12], n21 = te[1], n22 = te[5], n23 = te[9], n24 = te[13];
            double n31 = te[2], n32 = te[6], n33 = te[10], n34 = te[14], n41 = te[3], n42 = te[7], n43 = te[11], n44 = te[15];
            return
                n41 * (+n14 * n23 * n32 - n13 * n24 * n32 - n14 * n22 * n33 + n12 * n24 * n33 + n13 * n22 * n34 - n12 * n23 * n34) +
                n42 * (+n11 * n23 * n34 - n11 * n24 * n33 + n14 * n21 * n33 - n13 * n21 * n34 + n13 * n24 * n31 - n14 * n23 * n31) +
                n43 * (+n11 * n24 * n32 - n11 * n22 * n34 - n14 * n21 * n32 + n12 * n21 * n34 + n14 * n22 * n31 - n12 * n24 * n31) +
                n44 * (-n13 * n22 * n31 - n11 * n23 * n32 + n11 * n22 * n33 + n13 * n21 * n32 - n12 * n21 * n33 + n12 * n23 * n31);
        }
        public Matrix4 transpose()
        {
            var te = elements; double t;
            t = te[1]; te[1] = te[4]; te[4] = t; t = te[2]; te[2] = te[8]; te[8] = t; t = te[6]; te[6] = te[9]; te[9] = t;
            t = te[3]; te[3] = te[12]; te[12] = t; t = te[7]; te[7] = te[13]; te[13] = t; t = te[11]; te[11] = te[14]; te[14] = t;
            return this;
        }
        public Matrix4 setPosition(double x, double y, double z) { elements[12] = x; elements[13] = y; elements[14] = z; return this; }
        public Matrix4 setPosition(Vector3 v) { return setPosition(v.x, v.y, v.z); }
        public Matrix4 invert()
        {
            var te = elements;
            double n11 = te[0], n21 = te[1], n31 = te[2], n41 = te[3], n12 = te[4], n22 = te[5], n32 = te[6], n42 = te[7];
            double n13 = te[8], n23 = te[9], n33 = te[10], n43 = te[11], n14 = te[12], n24 = te[13], n34 = te[14], n44 = te[15];
            double t11 = n23 * n34 * n42 - n24 * n33 * n42 + n24 * n32 * n43 - n22 * n34 * n43 - n23 * n32 * n44 + n22 * n33 * n44;
            double t12 = n14 * n33 * n42 - n13 * n34 * n42 - n14 * n32 * n43 + n12 * n34 * n43 + n13 * n32 * n44 - n12 * n33 * n44;
            double t13 = n13 * n24 * n42 - n14 * n23 * n42 + n14 * n22 * n43 - n12 * n24 * n43 - n13 * n22 * n44 + n12 * n23 * n44;
            double t14 = n14 * n23 * n32 - n13 * n24 * n32 - n14 * n22 * n33 + n12 * n24 * n33 + n13 * n22 * n34 - n12 * n23 * n34;
            double det = n11 * t11 + n21 * t12 + n31 * t13 + n41 * t14;
            if (det == 0) return set(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            double detInv = 1 / det;
            te[0] = t11 * detInv;
            te[1] = (n24 * n33 * n41 - n23 * n34 * n41 - n24 * n31 * n43 + n21 * n34 * n43 + n23 * n31 * n44 - n21 * n33 * n44) * detInv;
            te[2] = (n22 * n34 * n41 - n24 * n32 * n41 + n24 * n31 * n42 - n21 * n34 * n42 - n22 * n31 * n44 + n21 * n32 * n44) * detInv;
            te[3] = (n23 * n32 * n41 - n22 * n33 * n41 - n23 * n31 * n42 + n21 * n33 * n42 + n22 * n31 * n43 - n21 * n32 * n43) * detInv;
            te[4] = t12 * detInv;
            te[5] = (n13 * n34 * n41 - n14 * n33 * n41 + n14 * n31 * n43 - n11 * n34 * n43 - n13 * n31 * n44 + n11 * n33 * n44) * detInv;
            te[6] = (n14 * n32 * n41 - n12 * n34 * n41 - n14 * n31 * n42 + n11 * n34 * n42 + n12 * n31 * n44 - n11 * n32 * n44) * detInv;
            te[7] = (n12 * n33 * n41 - n13 * n32 * n41 + n13 * n31 * n42 - n11 * n33 * n42 - n12 * n31 * n43 + n11 * n32 * n43) * detInv;
            te[8] = t13 * detInv;
            te[9] = (n14 * n23 * n41 - n13 * n24 * n41 - n14 * n21 * n43 + n11 * n24 * n43 + n13 * n21 * n44 - n11 * n23 * n44) * detInv;
            te[10] = (n12 * n24 * n41 - n14 * n22 * n41 + n14 * n21 * n42 - n11 * n24 * n42 - n12 * n21 * n44 + n11 * n22 * n44) * detInv;
            te[11] = (n13 * n22 * n41 - n12 * n23 * n41 - n13 * n21 * n42 + n11 * n23 * n42 + n12 * n21 * n43 - n11 * n22 * n43) * detInv;
            te[12] = t14 * detInv;
            te[13] = (n13 * n24 * n31 - n14 * n23 * n31 + n14 * n21 * n33 - n11 * n24 * n33 - n13 * n21 * n34 + n11 * n23 * n34) * detInv;
            te[14] = (n14 * n22 * n31 - n12 * n24 * n31 - n14 * n21 * n32 + n11 * n24 * n32 + n12 * n21 * n34 - n11 * n22 * n34) * detInv;
            te[15] = (n12 * n23 * n31 - n13 * n22 * n31 + n13 * n21 * n32 - n11 * n23 * n32 - n12 * n21 * n33 + n11 * n22 * n33) * detInv;
            return this;
        }
        public Matrix4 scale(Vector3 v)
        {
            var te = elements; double x = v.x, y = v.y, z = v.z;
            te[0] *= x; te[4] *= y; te[8] *= z; te[1] *= x; te[5] *= y; te[9] *= z;
            te[2] *= x; te[6] *= y; te[10] *= z; te[3] *= x; te[7] *= y; te[11] *= z;
            return this;
        }
        public double getMaxScaleOnAxis()
        {
            var te = elements;
            double sx = te[0] * te[0] + te[1] * te[1] + te[2] * te[2], sy = te[4] * te[4] + te[5] * te[5] + te[6] * te[6], sz = te[8] * te[8] + te[9] * te[9] + te[10] * te[10];
            return SM.Sqrt(SM.Max(sx, SM.Max(sy, sz)));
        }
        public Matrix4 makeTranslation(double x, double y, double z) { return set(1, 0, 0, x, 0, 1, 0, y, 0, 0, 1, z, 0, 0, 0, 1); }
        public Matrix4 makeTranslation(Vector3 v) { return makeTranslation(v.x, v.y, v.z); }
        public Matrix4 makeRotationX(double theta) { double c = SM.Cos(theta), s = SM.Sin(theta); return set(1, 0, 0, 0, 0, c, -s, 0, 0, s, c, 0, 0, 0, 0, 1); }
        public Matrix4 makeRotationY(double theta) { double c = SM.Cos(theta), s = SM.Sin(theta); return set(c, 0, s, 0, 0, 1, 0, 0, -s, 0, c, 0, 0, 0, 0, 1); }
        public Matrix4 makeRotationZ(double theta) { double c = SM.Cos(theta), s = SM.Sin(theta); return set(c, -s, 0, 0, s, c, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1); }
        public Matrix4 makeRotationAxis(Vector3 axis, double angle)
        {
            double c = SM.Cos(angle), s = SM.Sin(angle), t = 1 - c, x = axis.x, y = axis.y, z = axis.z, tx = t * x, ty = t * y;
            return set(tx * x + c, tx * y - s * z, tx * z + s * y, 0, tx * y + s * z, ty * y + c, ty * z - s * x, 0, tx * z - s * y, ty * z + s * x, t * z * z + c, 0, 0, 0, 0, 1);
        }
        public Matrix4 makeScale(double x, double y, double z) { return set(x, 0, 0, 0, 0, y, 0, 0, 0, 0, z, 0, 0, 0, 0, 1); }
        public Matrix4 makeShear(double xy, double xz, double yx, double yz, double zx, double zy) { return set(1, yx, zx, 0, xy, 1, zy, 0, xz, yz, 1, 0, 0, 0, 0, 1); }
        public Matrix4 compose(Vector3 position, Quaternion quaternion, Vector3 scale)
        {
            var te = elements;
            double x = quaternion.x, y = quaternion.y, z = quaternion.z, w = quaternion.w;
            double x2 = x + x, y2 = y + y, z2 = z + z, xx = x * x2, xy = x * y2, xz = x * z2, yy = y * y2, yz = y * z2, zz = z * z2, wx = w * x2, wy = w * y2, wz = w * z2;
            double sx = scale.x, sy = scale.y, sz = scale.z;
            te[0] = (1 - (yy + zz)) * sx; te[1] = (xy + wz) * sx; te[2] = (xz - wy) * sx; te[3] = 0;
            te[4] = (xy - wz) * sy; te[5] = (1 - (xx + zz)) * sy; te[6] = (yz + wx) * sy; te[7] = 0;
            te[8] = (xz + wy) * sz; te[9] = (yz - wx) * sz; te[10] = (1 - (xx + yy)) * sz; te[11] = 0;
            te[12] = position.x; te[13] = position.y; te[14] = position.z; te[15] = 1;
            return this;
        }
        public Matrix4 decompose(Vector3 position, Quaternion quaternion, Vector3 scale)
        {
            var te = elements; var v = new Vector3();
            double sx = v.set(te[0], te[1], te[2]).length(), sy = v.set(te[4], te[5], te[6]).length(), sz = v.set(te[8], te[9], te[10]).length();
            if (determinant() < 0) sx = -sx;
            position.x = te[12]; position.y = te[13]; position.z = te[14];
            var m1 = new Matrix4().copy(this);
            double invSX = 1 / sx, invSY = 1 / sy, invSZ = 1 / sz;
            var e = m1.elements;
            e[0] *= invSX; e[1] *= invSX; e[2] *= invSX; e[4] *= invSY; e[5] *= invSY; e[6] *= invSY; e[8] *= invSZ; e[9] *= invSZ; e[10] *= invSZ;
            quaternion.setFromRotationMatrix(m1);
            scale.x = sx; scale.y = sy; scale.z = sz;
            return this;
        }
        /// <summary>WebGL-style perspective projection (clip z from -1 to 1), like three.js.</summary>
        public Matrix4 makePerspective(double left, double right, double top, double bottom, double near, double far)
        {
            var te = elements;
            double x = 2 * near / (right - left), y = 2 * near / (top - bottom), a = (right + left) / (right - left), b = (top + bottom) / (top - bottom);
            double c = -(far + near) / (far - near), d = (-2 * far * near) / (far - near);
            te[0] = x; te[4] = 0; te[8] = a; te[12] = 0;
            te[1] = 0; te[5] = y; te[9] = b; te[13] = 0;
            te[2] = 0; te[6] = 0; te[10] = c; te[14] = d;
            te[3] = 0; te[7] = 0; te[11] = -1; te[15] = 0;
            return this;
        }
        public Matrix4 makeOrthographic(double left, double right, double top, double bottom, double near, double far)
        {
            var te = elements;
            double w = 1.0 / (right - left), h = 1.0 / (top - bottom), p = 1.0 / (far - near);
            double x = (right + left) * w, y = (top + bottom) * h, z = (far + near) * p, zInv = -2 * p;
            te[0] = 2 * w; te[4] = 0; te[8] = 0; te[12] = -x;
            te[1] = 0; te[5] = 2 * h; te[9] = 0; te[13] = -y;
            te[2] = 0; te[6] = 0; te[10] = zInv; te[14] = -z;
            te[3] = 0; te[7] = 0; te[11] = 0; te[15] = 1;
            return this;
        }
        public bool equals(Matrix4 m) { for (int i = 0; i < 16; i++) if (elements[i] != m.elements[i]) return false; return true; }
        public Matrix4 fromArray(double[] a, int o = 0) { Array.Copy(a, o, elements, 0, 16); return this; }
        public double[] toArray() { return (double[])elements.Clone(); }
        public double[] toArray(double[] a, int o = 0) { Array.Copy(elements, 0, a, o, 16); return a; }
    }

    public class Box3
    {
        public Vector3 min = new Vector3(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        public Vector3 max = new Vector3(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        public Box3() { }
        public Box3(Vector3 min, Vector3 max) { this.min = min; this.max = max; }
        public Box3 set(Vector3 min, Vector3 max) { this.min.copy(min); this.max.copy(max); return this; }
        public Box3 copy(Box3 b) { min.copy(b.min); max.copy(b.max); return this; }
        public Box3 clone() { return new Box3().copy(this); }
        public Box3 makeEmpty()
        {
            min.set(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
            max.set(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity); return this;
        }
        public bool isEmpty() { return max.x < min.x || max.y < min.y || max.z < min.z; }
        public Vector3 getCenter(Vector3 target) { return isEmpty() ? target.set(0, 0, 0) : target.addVectors(min, max).multiplyScalar(0.5); }
        public Vector3 getSize(Vector3 target) { return isEmpty() ? target.set(0, 0, 0) : target.subVectors(max, min); }
        public Box3 expandByPoint(Vector3 p) { min.min(p); max.max(p); return this; }
        public Box3 expandByVector(Vector3 v) { min.sub(v); max.add(v); return this; }
        public Box3 expandByScalar(double s) { min.addScalar(-s); max.addScalar(s); return this; }
        public Box3 setFromBufferAttribute(BufferAttribute a)
        {
            makeEmpty(); var v = new Vector3();
            for (int i = 0; i < a.count; i++) expandByPoint(v.fromBufferAttribute(a, i));
            return this;
        }
        public Box3 setFromPoints(System.Collections.Generic.IEnumerable<Vector3> points)
        {
            makeEmpty(); foreach (var p in points) expandByPoint(p); return this;
        }
        /// <summary>World-space box around an object and its children (uses each mesh's geometry bounding box, like three.js with precise = false).</summary>
        public Box3 setFromObject(Object3D obj, bool precise = false) { makeEmpty(); return expandByObject(obj, precise); }
        public Box3 expandByObject(Object3D obj, bool precise = false)
        {
            obj.updateWorldMatrix(false, false);
            var geometry = obj.geometry;
            if (geometry != null)
            {
                var pos = geometry.getAttribute("position");
                if (precise && pos != null)
                {
                    var v = new Vector3();
                    for (int i = 0; i < pos.count; i++)
                    {
                        if (obj is SkinnedMesh) ((SkinnedMesh)obj).getVertexPosition(i, v); else v.fromBufferAttribute(pos, i);
                        v.applyMatrix4(obj.matrixWorld); expandByPoint(v);
                    }
                }
                else
                {
                    if (geometry.boundingBox == null) geometry.computeBoundingBox();
                    var b = geometry.boundingBox.clone().applyMatrix4(obj.matrixWorld);
                    union(b);
                }
            }
            foreach (var c in obj.children) expandByObject(c, precise);
            return this;
        }
        public bool containsPoint(Vector3 p) { return p.x >= min.x && p.x <= max.x && p.y >= min.y && p.y <= max.y && p.z >= min.z && p.z <= max.z; }
        public bool intersectsBox(Box3 b) { return b.max.x >= min.x && b.min.x <= max.x && b.max.y >= min.y && b.min.y <= max.y && b.max.z >= min.z && b.min.z <= max.z; }
        public Box3 union(Box3 b) { min.min(b.min); max.max(b.max); return this; }
        public Box3 applyMatrix4(Matrix4 m)
        {
            if (isEmpty()) return this;
            var pts = new[] {
                new Vector3(min.x, min.y, min.z).applyMatrix4(m), new Vector3(min.x, min.y, max.z).applyMatrix4(m),
                new Vector3(min.x, max.y, min.z).applyMatrix4(m), new Vector3(min.x, max.y, max.z).applyMatrix4(m),
                new Vector3(max.x, min.y, min.z).applyMatrix4(m), new Vector3(max.x, min.y, max.z).applyMatrix4(m),
                new Vector3(max.x, max.y, min.z).applyMatrix4(m), new Vector3(max.x, max.y, max.z).applyMatrix4(m) };
            return setFromPoints(pts);
        }
        public Box3 translate(Vector3 offset) { min.add(offset); max.add(offset); return this; }
        public Sphere getBoundingSphere(Sphere target)
        {
            if (isEmpty()) { target.center.set(0, 0, 0); target.radius = -1; return target; }
            getCenter(target.center); target.radius = getSize(new Vector3()).length() * 0.5; return target;
        }
    }

    public class Sphere
    {
        public Vector3 center = new Vector3();
        public double radius = -1;
        public Sphere() { }
        public Sphere(Vector3 center, double radius) { this.center = center; this.radius = radius; }
        public Sphere copy(Sphere s) { center.copy(s.center); radius = s.radius; return this; }
        public Sphere clone() { return new Sphere().copy(this); }
        public bool containsPoint(Vector3 p) { return p.distanceToSquared(center) <= radius * radius; }
        public Sphere applyMatrix4(Matrix4 m) { center.applyMatrix4(m); radius = radius * m.getMaxScaleOnAxis(); return this; }
    }

    public class Plane
    {
        public Vector3 normal = new Vector3(1, 0, 0);
        public double constant;
        public Plane() { }
        public Plane(Vector3 normal, double constant = 0) { this.normal = normal; this.constant = constant; }
        public Plane set(Vector3 normal, double constant) { this.normal.copy(normal); this.constant = constant; return this; }
        public Plane setFromNormalAndCoplanarPoint(Vector3 n, Vector3 p) { normal.copy(n); constant = -p.dot(normal); return this; }
        public double distanceToPoint(Vector3 p) { return normal.dot(p) + constant; }
    }

    public class Ray
    {
        public Vector3 origin = new Vector3();
        public Vector3 direction = new Vector3(0, 0, -1);
        public Ray() { }
        public Ray(Vector3 origin, Vector3 direction) { this.origin = origin; this.direction = direction; }
        public Vector3 at(double t, Vector3 target) { return target.copy(origin).addScaledVector(direction, t); }
        /// <summary>Returns null when the ray misses the plane (like three.js).</summary>
        public Vector3 intersectPlane(Plane plane, Vector3 target)
        {
            double denominator = plane.normal.dot(direction);
            double t;
            if (denominator == 0) { if (plane.distanceToPoint(origin) == 0) t = 0; else return null; }
            else t = -(origin.dot(plane.normal) + plane.constant) / denominator;
            return t >= 0 ? at(t, target) : null;
        }
    }

    /// <summary>Only what the game needs: a ray from the camera, tested against planes.</summary>
    public class Raycaster
    {
        public Ray ray = new Ray();
        public double near = 0, far = double.PositiveInfinity;
        /// <summary>coords: normalized device coordinates (-1..1, y up).</summary>
        public void setFromCamera(Vector2 coords, Camera camera)
        {
            ray.origin.setFromMatrixPosition(camera.matrixWorld);
            ray.direction.set(coords.x, coords.y, 0.5).unproject(camera).sub(ray.origin).normalize();
        }
    }
}
