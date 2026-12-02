// three.js r180 ExtrudeGeometry in C#: a 2D Shape (with holes) pushed along Z, with optional bevels.
// Ported line by line from three/src/geometries/ExtrudeGeometry.js. Non-indexed; group 0 = the two lids, group 1 = the side walls.
// Not ported (the game does not use them): options.extrudePath (extruding along a 3D curve) and options.UVGenerator.
// Pure C#: nothing from UnityEngine in this file.
using System;
using System.Collections.Generic;
using SM = System.Math;

public static partial class THREE
{
    /// <summary>
    /// The options object of ExtrudeGeometry, with the three.js defaults.
    /// bevelSize left unset (null) means "bevelThickness - 0.1", as in three.js.
    /// </summary>
    public class ExtrudeOptions
    {
        /// <summary>Number of points on the curves.</summary>
        public double curveSegments = 12;
        /// <summary>Number of points used for subdividing segments along the depth of the extruded spline.</summary>
        public double steps = 1;
        /// <summary>Depth to extrude the shape.</summary>
        public double depth = 1;
        /// <summary>Whether to bevel the shape or not.</summary>
        public bool bevelEnabled = true;
        /// <summary>How deep into the original shape the bevel goes.</summary>
        public double bevelThickness = 0.2;
        /// <summary>Distance from the shape outline that the bevel extends. null = bevelThickness - 0.1.</summary>
        public double? bevelSize = null;
        /// <summary>Distance from the shape outline that the bevel starts.</summary>
        public double bevelOffset = 0;
        /// <summary>Number of bevel layers.</summary>
        public double bevelSegments = 3;
    }

    public class ExtrudeGeometry : BufferGeometry
    {
        static List<Shape> defaultShapes()
        {
            return new List<Shape> { new Shape(new[] { new Vector2(0.5, 0.5), new Vector2(-0.5, 0.5), new Vector2(-0.5, -0.5), new Vector2(0.5, -0.5) }) };
        }

        public ExtrudeGeometry() : this(defaultShapes(), null) { }
        public ExtrudeGeometry(Shape shape, ExtrudeOptions options = null) : this(shape == null ? defaultShapes() : new List<Shape> { shape }, options) { }
        public ExtrudeGeometry(IList<Shape> shapes, ExtrudeOptions options = null)
        {
            type = "ExtrudeGeometry";
            if (options == null) options = new ExtrudeOptions();

            var verticesArray = new List<double>();
            var uvArray = new List<double>();

            for (int i = 0, l = shapes.Count; i < l; i++)
            {
                var shape = shapes[i];
                addShape(shape, options, verticesArray, uvArray);
            }

            // build geometry

            setAttribute("position", new Float32BufferAttribute(verticesArray, 3));
            setAttribute("uv", new Float32BufferAttribute(uvArray, 2));

            computeVertexNormals();
        }
        public override BufferGeometry clone() { return clonePlain(); }

        // functions

        static void mergeOverlappingPoints(List<Vector2> points)
        {
            const double THRESHOLD = 1e-10;
            const double THRESHOLD_SQ = THRESHOLD * THRESHOLD;
            var prevPos = points[0];
            for (int i = 1; i <= points.Count; i++)
            {
                int currentIndex = i % points.Count;
                var currentPos = points[currentIndex];
                double dx = currentPos.x - prevPos.x;
                double dy = currentPos.y - prevPos.y;
                double distSq = dx * dx + dy * dy;

                double scalingFactorSqrt = SM.Max(
                    SM.Max(SM.Abs(currentPos.x), SM.Abs(currentPos.y)),
                    SM.Max(SM.Abs(prevPos.x), SM.Abs(prevPos.y))
                );
                double thresholdSqScaled = THRESHOLD_SQ * scalingFactorSqrt * scalingFactorSqrt;
                if (distSq <= thresholdSqScaled)
                {
                    points.RemoveAt(currentIndex);
                    i--;
                    continue;
                }

                prevPos = currentPos;
            }
        }

        static Vector2 scalePt2(Vector2 pt, Vector2 vec, double size)
        {
            if (vec == null) Embervale.JS.warn("THREE.ExtrudeGeometry: vec does not exist");

            return pt.clone().addScaledVector(vec, size);
        }

        // JS Math.sign (NaN stays NaN, so NaN never equals anything)
        static double jsSign(double v) { return v > 0 ? 1 : v < 0 ? -1 : v; }

        // Find directions for point movement

        static Vector2 getBevelVec(Vector2 inPt, Vector2 inPrev, Vector2 inNext)
        {
            // computes for inPt the corresponding point inPt' on a new contour
            //   shifted by 1 unit (length of normalized vector) to the left
            // if we walk along contour clockwise, this new contour is outside the old one
            //
            // inPt' is the intersection of the two lines parallel to the two
            //  adjacent edges of inPt at a distance of 1 unit on the left side.

            double v_trans_x, v_trans_y, shrink_by; // resulting translation vector for inPt

            // good reading for geometry algorithms (here: line-line intersection)
            // http://geomalgorithms.com/a05-_intersect-1.html

            double v_prev_x = inPt.x - inPrev.x,
                v_prev_y = inPt.y - inPrev.y;
            double v_next_x = inNext.x - inPt.x,
                v_next_y = inNext.y - inPt.y;

            double v_prev_lensq = (v_prev_x * v_prev_x + v_prev_y * v_prev_y);

            // check for collinear edges
            double collinear0 = (v_prev_x * v_next_y - v_prev_y * v_next_x);

            if (SM.Abs(collinear0) > NumberEPSILON)
            {
                // not collinear

                // length of vectors for normalizing

                double v_prev_len = SM.Sqrt(v_prev_lensq);
                double v_next_len = SM.Sqrt(v_next_x * v_next_x + v_next_y * v_next_y);

                // shift adjacent points by unit vectors to the left

                double ptPrevShift_x = (inPrev.x - v_prev_y / v_prev_len);
                double ptPrevShift_y = (inPrev.y + v_prev_x / v_prev_len);

                double ptNextShift_x = (inNext.x - v_next_y / v_next_len);
                double ptNextShift_y = (inNext.y + v_next_x / v_next_len);

                // scaling factor for v_prev to intersection point

                double sf = ((ptNextShift_x - ptPrevShift_x) * v_next_y -
                        (ptNextShift_y - ptPrevShift_y) * v_next_x) /
                    (v_prev_x * v_next_y - v_prev_y * v_next_x);

                // vector from inPt to intersection point

                v_trans_x = (ptPrevShift_x + v_prev_x * sf - inPt.x);
                v_trans_y = (ptPrevShift_y + v_prev_y * sf - inPt.y);

                // Don't normalize!, otherwise sharp corners become ugly
                //  but prevent crazy spikes
                double v_trans_lensq = (v_trans_x * v_trans_x + v_trans_y * v_trans_y);
                if (v_trans_lensq <= 2)
                {
                    return new Vector2(v_trans_x, v_trans_y);
                }
                else
                {
                    shrink_by = SM.Sqrt(v_trans_lensq / 2);
                }
            }
            else
            {
                // handle special case of collinear edges

                bool direction_eq = false; // assumes: opposite

                if (v_prev_x > NumberEPSILON)
                {
                    if (v_next_x > NumberEPSILON)
                    {
                        direction_eq = true;
                    }
                }
                else
                {
                    if (v_prev_x < -NumberEPSILON)
                    {
                        if (v_next_x < -NumberEPSILON)
                        {
                            direction_eq = true;
                        }
                    }
                    else
                    {
                        if (jsSign(v_prev_y) == jsSign(v_next_y))
                        {
                            direction_eq = true;
                        }
                    }
                }

                if (direction_eq)
                {
                    // console.log("Warning: lines are a straight sequence");
                    v_trans_x = -v_prev_y;
                    v_trans_y = v_prev_x;
                    shrink_by = SM.Sqrt(v_prev_lensq);
                }
                else
                {
                    // console.log("Warning: lines are a straight spike");
                    v_trans_x = v_prev_x;
                    v_trans_y = v_prev_y;
                    shrink_by = SM.Sqrt(v_prev_lensq / 2);
                }
            }

            return new Vector2(v_trans_x / shrink_by, v_trans_y / shrink_by);
        }

        void addShape(Shape shape, ExtrudeOptions options, List<double> verticesArray, List<double> uvArray)
        {
            var placeholder = new List<double>();

            // options

            double curveSegments = options.curveSegments;
            int steps = (int)options.steps;
            double depth = options.depth;

            bool bevelEnabled = options.bevelEnabled;
            double bevelThickness = options.bevelThickness;
            double bevelSize = options.bevelSize != null ? options.bevelSize.Value : bevelThickness - 0.1;
            double bevelOffset = options.bevelOffset;
            int bevelSegments = (int)options.bevelSegments;

            // Safeguards if bevels are not enabled

            if (!bevelEnabled)
            {
                bevelSegments = 0;
                bevelThickness = 0;
                bevelSize = 0;
                bevelOffset = 0;
            }

            // Variables initialization

            var shapePoints = shape.extractPoints(curveSegments);

            var vertices = shapePoints.shape;
            var holes = shapePoints.holes;

            bool reverse = !ShapeUtils.isClockWise(vertices);

            if (reverse)
            {
                vertices.Reverse();

                // Maybe we should also check if holes are in the opposite direction, just to be safe ...

                for (int h = 0, hl = holes.Count; h < hl; h++)
                {
                    var ahole = holes[h];

                    if (ShapeUtils.isClockWise(ahole))
                    {
                        ahole.Reverse();
                    }
                }
            }

            mergeOverlappingPoints(vertices);
            for (int h = 0; h < holes.Count; h++) mergeOverlappingPoints(holes[h]);

            int numHoles = holes.Count;

            /* Vertices */

            var contour = vertices; // vertices has all points but contour has only points of circumference

            vertices = new List<Vector2>(vertices);
            for (int h = 0; h < numHoles; h++)
            {
                var ahole = holes[h];

                vertices.AddRange(ahole);
            }

            int vlen = vertices.Count;

            var contourMovements = new List<Vector2>();

            for (int i = 0, il = contour.Count, j = il - 1, k = i + 1; i < il; i++, j++, k++)
            {
                if (j == il) j = 0;
                if (k == il) k = 0;

                //  (j)---(i)---(k)
                // console.log('i,j,k', i, j , k)

                contourMovements.Add(getBevelVec(contour[i], contour[j], contour[k]));
            }

            var holesMovements = new List<List<Vector2>>();
            List<Vector2> oneHoleMovements; var verticesMovements = new List<Vector2>(contourMovements);

            for (int h = 0, hl = numHoles; h < hl; h++)
            {
                var ahole = holes[h];

                oneHoleMovements = new List<Vector2>();

                for (int i = 0, il = ahole.Count, j = il - 1, k = i + 1; i < il; i++, j++, k++)
                {
                    if (j == il) j = 0;
                    if (k == il) k = 0;

                    //  (j)---(i)---(k)
                    oneHoleMovements.Add(getBevelVec(ahole[i], ahole[j], ahole[k]));
                }

                holesMovements.Add(oneHoleMovements);
                verticesMovements.AddRange(oneHoleMovements);
            }

            void v(double x, double y, double z)
            {
                placeholder.Add(x);
                placeholder.Add(y);
                placeholder.Add(z);
            }

            List<int[]> faces;

            if (bevelSegments == 0)
            {
                faces = ShapeUtils.triangulateShape(contour, holes);
            }
            else
            {
                var contractedContourVertices = new List<Vector2>();
                var expandedHoleVertices = new List<List<Vector2>>();

                // Loop bevelSegments, 1 for the front, 1 for the back

                for (int b = 0; b < bevelSegments; b++)
                {
                    //for ( b = bevelSegments; b > 0; b -- ) {

                    double t = (double)b / bevelSegments;
                    double z = bevelThickness * SM.Cos(t * SM.PI / 2);
                    double bs2 = bevelSize * SM.Sin(t * SM.PI / 2) + bevelOffset;

                    // contract shape

                    for (int i = 0, il = contour.Count; i < il; i++)
                    {
                        var vert = scalePt2(contour[i], contourMovements[i], bs2);

                        v(vert.x, vert.y, -z);
                        if (t == 0) contractedContourVertices.Add(vert);
                    }

                    // expand holes

                    for (int h = 0, hl = numHoles; h < hl; h++)
                    {
                        var ahole = holes[h];
                        oneHoleMovements = holesMovements[h];
                        var oneHoleVertices = new List<Vector2>();
                        for (int i = 0, il = ahole.Count; i < il; i++)
                        {
                            var vert = scalePt2(ahole[i], oneHoleMovements[i], bs2);

                            v(vert.x, vert.y, -z);
                            if (t == 0) oneHoleVertices.Add(vert);
                        }

                        if (t == 0) expandedHoleVertices.Add(oneHoleVertices);
                    }
                }

                faces = ShapeUtils.triangulateShape(contractedContourVertices, expandedHoleVertices);
            }

            int flen = faces.Count;

            double bs = bevelSize + bevelOffset;

            // Back facing vertices

            for (int i = 0; i < vlen; i++)
            {
                var vert = bevelEnabled ? scalePt2(vertices[i], verticesMovements[i], bs) : vertices[i];

                v(vert.x, vert.y, 0);
            }

            // Add stepped vertices...
            // Including front facing vertices

            for (int s = 1; s <= steps; s++)
            {
                for (int i = 0; i < vlen; i++)
                {
                    var vert = bevelEnabled ? scalePt2(vertices[i], verticesMovements[i], bs) : vertices[i];

                    v(vert.x, vert.y, depth / steps * s);
                }
            }

            // Add bevel segments planes

            //for ( b = 1; b <= bevelSegments; b ++ ) {
            for (int b = bevelSegments - 1; b >= 0; b--)
            {
                double t = (double)b / bevelSegments;
                double z = bevelThickness * SM.Cos(t * SM.PI / 2);
                double bs2 = bevelSize * SM.Sin(t * SM.PI / 2) + bevelOffset;

                // contract shape

                for (int i = 0, il = contour.Count; i < il; i++)
                {
                    var vert = scalePt2(contour[i], contourMovements[i], bs2);
                    v(vert.x, vert.y, depth + z);
                }

                // expand holes

                for (int h = 0, hl = holes.Count; h < hl; h++)
                {
                    var ahole = holes[h];
                    oneHoleMovements = holesMovements[h];

                    for (int i = 0, il = ahole.Count; i < il; i++)
                    {
                        var vert = scalePt2(ahole[i], oneHoleMovements[i], bs2);

                        v(vert.x, vert.y, depth + z);
                    }
                }
            }

            /////  Internal functions

            void addVertex(int index)
            {
                verticesArray.Add(placeholder[index * 3 + 0]);
                verticesArray.Add(placeholder[index * 3 + 1]);
                verticesArray.Add(placeholder[index * 3 + 2]);
            }

            void addUV(Vector2 vector2)
            {
                uvArray.Add(vector2.x);
                uvArray.Add(vector2.y);
            }

            void f3(int a, int b, int c)
            {
                addVertex(a);
                addVertex(b);
                addVertex(c);

                int nextIndex = verticesArray.Count / 3;
                var uvs = WorldUVGenerator.generateTopUV(verticesArray, nextIndex - 3, nextIndex - 2, nextIndex - 1);

                addUV(uvs[0]);
                addUV(uvs[1]);
                addUV(uvs[2]);
            }

            void f4(int a, int b, int c, int d)
            {
                addVertex(a);
                addVertex(b);
                addVertex(d);

                addVertex(b);
                addVertex(c);
                addVertex(d);

                int nextIndex = verticesArray.Count / 3;
                var uvs = WorldUVGenerator.generateSideWallUV(verticesArray, nextIndex - 6, nextIndex - 3, nextIndex - 2, nextIndex - 1);

                addUV(uvs[0]);
                addUV(uvs[1]);
                addUV(uvs[3]);

                addUV(uvs[1]);
                addUV(uvs[2]);
                addUV(uvs[3]);
            }

            void buildLidFaces()
            {
                int start = verticesArray.Count / 3;

                if (bevelEnabled)
                {
                    int layer = 0; // steps + 1
                    int offset = vlen * layer;

                    // Bottom faces

                    for (int i = 0; i < flen; i++)
                    {
                        var face = faces[i];
                        f3(face[2] + offset, face[1] + offset, face[0] + offset);
                    }

                    layer = steps + bevelSegments * 2;
                    offset = vlen * layer;

                    // Top faces

                    for (int i = 0; i < flen; i++)
                    {
                        var face = faces[i];
                        f3(face[0] + offset, face[1] + offset, face[2] + offset);
                    }
                }
                else
                {
                    // Bottom faces

                    for (int i = 0; i < flen; i++)
                    {
                        var face = faces[i];
                        f3(face[2], face[1], face[0]);
                    }

                    // Top faces

                    for (int i = 0; i < flen; i++)
                    {
                        var face = faces[i];
                        f3(face[0] + vlen * steps, face[1] + vlen * steps, face[2] + vlen * steps);
                    }
                }

                addGroup(start, verticesArray.Count / 3 - start, 0);
            }

            void sidewalls(List<Vector2> wcontour, int layeroffset)
            {
                int i = wcontour.Count;

                while (--i >= 0)
                {
                    int j = i;
                    int k = i - 1;
                    if (k < 0) k = wcontour.Count - 1;

                    //console.log('b', i,j, i-1, k,vertices.length);

                    for (int s = 0, sl = (steps + bevelSegments * 2); s < sl; s++)
                    {
                        int slen1 = vlen * s;
                        int slen2 = vlen * (s + 1);

                        int a = layeroffset + j + slen1,
                            b = layeroffset + k + slen1,
                            c = layeroffset + k + slen2,
                            d = layeroffset + j + slen2;

                        f4(a, b, c, d);
                    }
                }
            }

            // Create faces for the z-sides of the shape

            void buildSideFaces()
            {
                int start = verticesArray.Count / 3;
                int layeroffset = 0;
                sidewalls(contour, layeroffset);
                layeroffset += contour.Count;

                for (int h = 0, hl = holes.Count; h < hl; h++)
                {
                    var ahole = holes[h];
                    sidewalls(ahole, layeroffset);

                    //, true
                    layeroffset += ahole.Count;
                }

                addGroup(start, verticesArray.Count / 3 - start, 1);
            }

            /* Faces */

            // Top and bottom faces

            buildLidFaces();

            // Sides faces

            buildSideFaces();
        }

        static class WorldUVGenerator
        {
            public static Vector2[] generateTopUV(List<double> vertices, int indexA, int indexB, int indexC)
            {
                double a_x = vertices[indexA * 3];
                double a_y = vertices[indexA * 3 + 1];
                double b_x = vertices[indexB * 3];
                double b_y = vertices[indexB * 3 + 1];
                double c_x = vertices[indexC * 3];
                double c_y = vertices[indexC * 3 + 1];

                return new[] {
                    new Vector2(a_x, a_y),
                    new Vector2(b_x, b_y),
                    new Vector2(c_x, c_y)
                };
            }

            public static Vector2[] generateSideWallUV(List<double> vertices, int indexA, int indexB, int indexC, int indexD)
            {
                double a_x = vertices[indexA * 3];
                double a_y = vertices[indexA * 3 + 1];
                double a_z = vertices[indexA * 3 + 2];
                double b_x = vertices[indexB * 3];
                double b_y = vertices[indexB * 3 + 1];
                double b_z = vertices[indexB * 3 + 2];
                double c_x = vertices[indexC * 3];
                double c_y = vertices[indexC * 3 + 1];
                double c_z = vertices[indexC * 3 + 2];
                double d_x = vertices[indexD * 3];
                double d_y = vertices[indexD * 3 + 1];
                double d_z = vertices[indexD * 3 + 2];

                if (SM.Abs(a_y - b_y) < SM.Abs(a_x - b_x))
                {
                    return new[] {
                        new Vector2(a_x, 1 - a_z),
                        new Vector2(b_x, 1 - b_z),
                        new Vector2(c_x, 1 - c_z),
                        new Vector2(d_x, 1 - d_z)
                    };
                }
                else
                {
                    return new[] {
                        new Vector2(a_y, 1 - a_z),
                        new Vector2(b_y, 1 - b_z),
                        new Vector2(c_y, 1 - c_z),
                        new Vector2(d_y, 1 - d_z)
                    };
                }
            }
        }
    }
}
