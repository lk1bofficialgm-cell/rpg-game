// three.js r180 PolyhedronGeometry and its children (Icosahedron, Dodecahedron, Octahedron, Tetrahedron) in C#.
// Ported line by line from three/src/geometries/PolyhedronGeometry.js and friends. Non-indexed, like three.js.
// Pure C#: nothing from UnityEngine in this file.
using System;
using System.Collections.Generic;
using SM = System.Math;

public static partial class THREE
{
    public class PolyhedronGeometry : BufferGeometry
    {
        public PolyhedronGeometry(IList<double> vertices = null, IList<int> indices = null, double radius = 1, double detail = 0)
        {
            type = "PolyhedronGeometry";
            if (vertices == null) vertices = new double[0];
            if (indices == null) indices = new int[0];

            // default buffer data
            var vertexBuffer = new List<double>();
            var uvBuffer = new List<double>();

            // helper functions

            void pushVertex(Vector3 vertex)
            {
                vertexBuffer.Add(vertex.x); vertexBuffer.Add(vertex.y); vertexBuffer.Add(vertex.z);
            }

            void getVertexByIndex(int index, Vector3 vertex)
            {
                int stride = index * 3;

                vertex.x = vertices[stride + 0];
                vertex.y = vertices[stride + 1];
                vertex.z = vertices[stride + 2];
            }

            void subdivideFace(Vector3 a, Vector3 b, Vector3 c, double sdetail)
            {
                double cols = sdetail + 1;

                // we use this multidimensional array as a data structure for creating the subdivision
                var v = new List<List<Vector3>>();

                // construct all of the vertices for this subdivision
                for (int i = 0; i <= cols; i++)
                {
                    v.Add(new List<Vector3>());

                    var aj = a.clone().lerp(c, i / cols);
                    var bj = b.clone().lerp(c, i / cols);

                    double rows = cols - i;

                    for (int j = 0; j <= rows; j++)
                    {
                        if (j == 0 && i == cols)
                        {
                            v[i].Add(aj);
                        }
                        else
                        {
                            v[i].Add(aj.clone().lerp(bj, j / rows));
                        }
                    }
                }

                // construct all of the faces
                for (int i = 0; i < cols; i++)
                {
                    for (int j = 0; j < 2 * (cols - i) - 1; j++)
                    {
                        int k = j / 2;

                        if (j % 2 == 0)
                        {
                            pushVertex(v[i][k + 1]);
                            pushVertex(v[i + 1][k]);
                            pushVertex(v[i][k]);
                        }
                        else
                        {
                            pushVertex(v[i][k + 1]);
                            pushVertex(v[i + 1][k + 1]);
                            pushVertex(v[i + 1][k]);
                        }
                    }
                }
            }

            void subdivide(double sdetail)
            {
                var a = new Vector3();
                var b = new Vector3();
                var c = new Vector3();

                // iterate over all faces and apply a subdivision with the given detail value
                for (int i = 0; i < indices.Count; i += 3)
                {
                    // get the vertices of the face
                    getVertexByIndex(indices[i + 0], a);
                    getVertexByIndex(indices[i + 1], b);
                    getVertexByIndex(indices[i + 2], c);

                    // perform subdivision
                    subdivideFace(a, b, c, sdetail);
                }
            }

            void applyRadius(double r)
            {
                var vertex = new Vector3();

                // iterate over the entire buffer and apply the radius to each vertex
                for (int i = 0; i < vertexBuffer.Count; i += 3)
                {
                    vertex.x = vertexBuffer[i + 0];
                    vertex.y = vertexBuffer[i + 1];
                    vertex.z = vertexBuffer[i + 2];

                    vertex.normalize().multiplyScalar(r);

                    vertexBuffer[i + 0] = vertex.x;
                    vertexBuffer[i + 1] = vertex.y;
                    vertexBuffer[i + 2] = vertex.z;
                }
            }

            // Angle around the Y axis, counter-clockwise when looking from above.
            double azimuth(Vector3 vector)
            {
                return SM.Atan2(vector.z, -vector.x);
            }

            // Angle above the XZ plane.
            double inclination(Vector3 vector)
            {
                return SM.Atan2(-vector.y, SM.Sqrt((vector.x * vector.x) + (vector.z * vector.z)));
            }

            void correctUV(Vector2 uv, int stride, Vector3 vector, double azi)
            {
                if ((azi < 0) && (uv.x == 1))
                {
                    uvBuffer[stride] = uv.x - 1;
                }

                if ((vector.x == 0) && (vector.z == 0))
                {
                    uvBuffer[stride] = azi / 2 / SM.PI + 0.5;
                }
            }

            void correctUVs()
            {
                var a = new Vector3();
                var b = new Vector3();
                var c = new Vector3();

                var centroid = new Vector3();

                var uvA = new Vector2();
                var uvB = new Vector2();
                var uvC = new Vector2();

                for (int i = 0, j = 0; i < vertexBuffer.Count; i += 9, j += 6)
                {
                    a.set(vertexBuffer[i + 0], vertexBuffer[i + 1], vertexBuffer[i + 2]);
                    b.set(vertexBuffer[i + 3], vertexBuffer[i + 4], vertexBuffer[i + 5]);
                    c.set(vertexBuffer[i + 6], vertexBuffer[i + 7], vertexBuffer[i + 8]);

                    uvA.set(uvBuffer[j + 0], uvBuffer[j + 1]);
                    uvB.set(uvBuffer[j + 2], uvBuffer[j + 3]);
                    uvC.set(uvBuffer[j + 4], uvBuffer[j + 5]);

                    centroid.copy(a).add(b).add(c).divideScalar(3);

                    double azi = azimuth(centroid);

                    correctUV(uvA, j + 0, a, azi);
                    correctUV(uvB, j + 2, b, azi);
                    correctUV(uvC, j + 4, c, azi);
                }
            }

            void correctSeam()
            {
                // handle case when face straddles the seam, see #3269
                for (int i = 0; i < uvBuffer.Count; i += 6)
                {
                    // uv data of a single face
                    double x0 = uvBuffer[i + 0];
                    double x1 = uvBuffer[i + 2];
                    double x2 = uvBuffer[i + 4];

                    double max = SM.Max(x0, SM.Max(x1, x2));
                    double min = SM.Min(x0, SM.Min(x1, x2));

                    // 0.9 is somewhat arbitrary
                    if (max > 0.9 && min < 0.1)
                    {
                        if (x0 < 0.2) uvBuffer[i + 0] += 1;
                        if (x1 < 0.2) uvBuffer[i + 2] += 1;
                        if (x2 < 0.2) uvBuffer[i + 4] += 1;
                    }
                }
            }

            void generateUVs()
            {
                var vertex = new Vector3();

                for (int i = 0; i < vertexBuffer.Count; i += 3)
                {
                    vertex.x = vertexBuffer[i + 0];
                    vertex.y = vertexBuffer[i + 1];
                    vertex.z = vertexBuffer[i + 2];

                    double u = azimuth(vertex) / 2 / SM.PI + 0.5;
                    double v = inclination(vertex) / SM.PI + 0.5;
                    uvBuffer.Add(u); uvBuffer.Add(1 - v);
                }

                correctUVs();

                correctSeam();
            }

            // the subdivision creates the vertex buffer data
            subdivide(detail);

            // all vertices should lie on a conceptual sphere with a given radius
            applyRadius(radius);

            // finally, create the uv data
            generateUVs();

            // build non-indexed geometry
            setAttribute("position", new Float32BufferAttribute(vertexBuffer, 3));
            setAttribute("normal", new Float32BufferAttribute(new List<double>(vertexBuffer), 3));
            setAttribute("uv", new Float32BufferAttribute(uvBuffer, 2));

            if (detail == 0)
            {
                computeVertexNormals(); // flat normals
            }
            else
            {
                normalizeNormals(); // smooth normals
            }
        }
        public override BufferGeometry clone() { return clonePlain(); }
    }

    public class IcosahedronGeometry : PolyhedronGeometry
    {
        static readonly double t = (1 + SM.Sqrt(5)) / 2;
        static readonly double[] VERTICES = {
            -1, t, 0, 1, t, 0, -1, -t, 0, 1, -t, 0,
            0, -1, t, 0, 1, t, 0, -1, -t, 0, 1, -t,
            t, 0, -1, t, 0, 1, -t, 0, -1, -t, 0, 1
        };
        static readonly int[] INDICES = {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
            1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
            4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
        };
        public IcosahedronGeometry(double radius = 1, double detail = 0) : base(VERTICES, INDICES, radius, detail)
        {
            type = "IcosahedronGeometry";
        }
    }

    public class DodecahedronGeometry : PolyhedronGeometry
    {
        static readonly double t = (1 + SM.Sqrt(5)) / 2;
        static readonly double r = 1 / t;
        static readonly double[] VERTICES = {
            // (±1, ±1, ±1)
            -1, -1, -1, -1, -1, 1,
            -1, 1, -1, -1, 1, 1,
            1, -1, -1, 1, -1, 1,
            1, 1, -1, 1, 1, 1,

            // (0, ±1/φ, ±φ)
            0, -r, -t, 0, -r, t,
            0, r, -t, 0, r, t,

            // (±1/φ, ±φ, 0)
            -r, -t, 0, -r, t, 0,
            r, -t, 0, r, t, 0,

            // (±φ, 0, ±1/φ)
            -t, 0, -r, t, 0, -r,
            -t, 0, r, t, 0, r
        };
        static readonly int[] INDICES = {
            3, 11, 7, 3, 7, 15, 3, 15, 13,
            7, 19, 17, 7, 17, 6, 7, 6, 15,
            17, 4, 8, 17, 8, 10, 17, 10, 6,
            8, 0, 16, 8, 16, 2, 8, 2, 10,
            0, 12, 1, 0, 1, 18, 0, 18, 16,
            6, 10, 2, 6, 2, 13, 6, 13, 15,
            2, 16, 18, 2, 18, 3, 2, 3, 13,
            18, 1, 9, 18, 9, 11, 18, 11, 3,
            4, 14, 12, 4, 12, 0, 4, 0, 8,
            11, 9, 5, 11, 5, 19, 11, 19, 7,
            19, 5, 14, 19, 14, 4, 19, 4, 17,
            1, 12, 14, 1, 14, 5, 1, 5, 9
        };
        public DodecahedronGeometry(double radius = 1, double detail = 0) : base(VERTICES, INDICES, radius, detail)
        {
            type = "DodecahedronGeometry";
        }
    }

    public class OctahedronGeometry : PolyhedronGeometry
    {
        static readonly double[] VERTICES = {
            1, 0, 0, -1, 0, 0, 0, 1, 0,
            0, -1, 0, 0, 0, 1, 0, 0, -1
        };
        static readonly int[] INDICES = {
            0, 2, 4, 0, 4, 3, 0, 3, 5,
            0, 5, 2, 1, 2, 5, 1, 5, 3,
            1, 3, 4, 1, 4, 2
        };
        public OctahedronGeometry(double radius = 1, double detail = 0) : base(VERTICES, INDICES, radius, detail)
        {
            type = "OctahedronGeometry";
        }
    }

    public class TetrahedronGeometry : PolyhedronGeometry
    {
        static readonly double[] VERTICES = {
            1, 1, 1, -1, -1, 1, -1, 1, -1, 1, -1, -1
        };
        static readonly int[] INDICES = {
            2, 1, 0, 0, 3, 2, 1, 3, 0, 2, 3, 1
        };
        public TetrahedronGeometry(double radius = 1, double detail = 0) : base(VERTICES, INDICES, radius, detail)
        {
            type = "TetrahedronGeometry";
        }
    }
}
