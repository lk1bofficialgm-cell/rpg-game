// three.js r180 shape makers in C#: Box, Plane, Circle, Ring, Cylinder, Cone, Sphere, Torus, Capsule.
// Ported line by line from three/src/geometries/*.js: same arguments, same defaults, same vertices / normals / uvs / indices / groups.
// Segment counts are `double` like every JS number (whole numbers are what the game passes).
// Pure C#: nothing from UnityEngine in this file.
using System;
using System.Collections.Generic;
using SM = System.Math;

public static partial class THREE
{
    public partial class BufferGeometry
    {
        /// <summary>What the shape makers' clone() returns: a plain BufferGeometry copy that keeps the three.js type name.</summary>
        protected BufferGeometry clonePlain() { var g = new BufferGeometry().copy(this); g.type = type; return g; }
    }

    public class BoxGeometry : BufferGeometry
    {
        public BoxGeometry(double width = 1, double height = 1, double depth = 1, double widthSegments = 1, double heightSegments = 1, double depthSegments = 1)
        {
            type = "BoxGeometry";

            int iWidthSegments = (int)SM.Floor(widthSegments);
            int iHeightSegments = (int)SM.Floor(heightSegments);
            int iDepthSegments = (int)SM.Floor(depthSegments);

            // buffers
            var indices = new List<int>();
            var vertices = new List<double>();
            var normals = new List<double>();
            var uvs = new List<double>();

            // helper variables
            int numberOfVertices = 0;
            int groupStart = 0;

            void buildPlane(string u, string v, string w, double udir, double vdir, double pwidth, double pheight, double pdepth, int gridX, int gridY, int materialIndex)
            {
                double segmentWidth = pwidth / gridX;
                double segmentHeight = pheight / gridY;

                double widthHalf = pwidth / 2;
                double heightHalf = pheight / 2;
                double depthHalf = pdepth / 2;

                int gridX1 = gridX + 1;
                int gridY1 = gridY + 1;

                int vertexCounter = 0;
                int groupCount = 0;

                var vector = new Vector3();

                // generate vertices, normals and uvs
                for (int iy = 0; iy < gridY1; iy++)
                {
                    double y = iy * segmentHeight - heightHalf;
                    for (int ix = 0; ix < gridX1; ix++)
                    {
                        double x = ix * segmentWidth - widthHalf;

                        // set values to correct vector component
                        vector[u] = x * udir;
                        vector[v] = y * vdir;
                        vector[w] = depthHalf;

                        // now apply vector to vertex buffer
                        vertices.Add(vector.x); vertices.Add(vector.y); vertices.Add(vector.z);

                        // set values to correct vector component
                        vector[u] = 0;
                        vector[v] = 0;
                        vector[w] = pdepth > 0 ? 1 : -1;

                        // now apply vector to normal buffer
                        normals.Add(vector.x); normals.Add(vector.y); normals.Add(vector.z);

                        // uvs
                        uvs.Add((double)ix / gridX);
                        uvs.Add(1 - ((double)iy / gridY));

                        // counters
                        vertexCounter += 1;
                    }
                }

                // indices
                // 1. you need three indices to draw a single face
                // 2. a single segment consists of two faces
                // 3. so we need to generate six (2*3) indices per segment
                for (int iy = 0; iy < gridY; iy++)
                {
                    for (int ix = 0; ix < gridX; ix++)
                    {
                        int a = numberOfVertices + ix + gridX1 * iy;
                        int b = numberOfVertices + ix + gridX1 * (iy + 1);
                        int c = numberOfVertices + (ix + 1) + gridX1 * (iy + 1);
                        int d = numberOfVertices + (ix + 1) + gridX1 * iy;

                        // faces
                        indices.Add(a); indices.Add(b); indices.Add(d);
                        indices.Add(b); indices.Add(c); indices.Add(d);

                        // increase counter
                        groupCount += 6;
                    }
                }

                // add a group to the geometry. this will ensure multi material support
                addGroup(groupStart, groupCount, materialIndex);

                // calculate new start value for groups
                groupStart += groupCount;

                // update total number of vertices
                numberOfVertices += vertexCounter;
            }

            // build each side of the box geometry
            buildPlane("z", "y", "x", -1, -1, depth, height, width, iDepthSegments, iHeightSegments, 0); // px
            buildPlane("z", "y", "x", 1, -1, depth, height, -width, iDepthSegments, iHeightSegments, 1); // nx
            buildPlane("x", "z", "y", 1, 1, width, depth, height, iWidthSegments, iDepthSegments, 2); // py
            buildPlane("x", "z", "y", 1, -1, width, depth, -height, iWidthSegments, iDepthSegments, 3); // ny
            buildPlane("x", "y", "z", 1, -1, width, height, depth, iWidthSegments, iHeightSegments, 4); // pz
            buildPlane("x", "y", "z", -1, -1, width, height, -depth, iWidthSegments, iHeightSegments, 5); // nz

            // build geometry
            setIndex(indices);
            setAttribute("position", new Float32BufferAttribute(vertices, 3));
            setAttribute("normal", new Float32BufferAttribute(normals, 3));
            setAttribute("uv", new Float32BufferAttribute(uvs, 2));
        }
        public override BufferGeometry clone() { return clonePlain(); }
    }

    public class PlaneGeometry : BufferGeometry
    {
        public PlaneGeometry(double width = 1, double height = 1, double widthSegments = 1, double heightSegments = 1)
        {
            type = "PlaneGeometry";

            double width_half = width / 2;
            double height_half = height / 2;

            int gridX = (int)SM.Floor(widthSegments);
            int gridY = (int)SM.Floor(heightSegments);

            int gridX1 = gridX + 1;
            int gridY1 = gridY + 1;

            double segment_width = width / gridX;
            double segment_height = height / gridY;

            var indices = new List<int>();
            var vertices = new List<double>();
            var normals = new List<double>();
            var uvs = new List<double>();

            for (int iy = 0; iy < gridY1; iy++)
            {
                double y = iy * segment_height - height_half;
                for (int ix = 0; ix < gridX1; ix++)
                {
                    double x = ix * segment_width - width_half;

                    vertices.Add(x); vertices.Add(-y); vertices.Add(0);
                    normals.Add(0); normals.Add(0); normals.Add(1);

                    uvs.Add((double)ix / gridX);
                    uvs.Add(1 - ((double)iy / gridY));
                }
            }

            for (int iy = 0; iy < gridY; iy++)
            {
                for (int ix = 0; ix < gridX; ix++)
                {
                    int a = ix + gridX1 * iy;
                    int b = ix + gridX1 * (iy + 1);
                    int c = (ix + 1) + gridX1 * (iy + 1);
                    int d = (ix + 1) + gridX1 * iy;

                    indices.Add(a); indices.Add(b); indices.Add(d);
                    indices.Add(b); indices.Add(c); indices.Add(d);
                }
            }

            setIndex(indices);
            setAttribute("position", new Float32BufferAttribute(vertices, 3));
            setAttribute("normal", new Float32BufferAttribute(normals, 3));
            setAttribute("uv", new Float32BufferAttribute(uvs, 2));
        }
        public override BufferGeometry clone() { return clonePlain(); }
    }

    public class CircleGeometry : BufferGeometry
    {
        public CircleGeometry(double radius = 1, double segments = 32, double thetaStart = 0, double thetaLength = SM.PI * 2)
        {
            type = "CircleGeometry";

            segments = SM.Max(3, segments);

            // buffers
            var indices = new List<int>();
            var vertices = new List<double>();
            var normals = new List<double>();
            var uvs = new List<double>();

            // helper variables
            var vertex = new Vector3();
            var uv = new Vector2();

            // center point
            vertices.Add(0); vertices.Add(0); vertices.Add(0);
            normals.Add(0); normals.Add(0); normals.Add(1);
            uvs.Add(0.5); uvs.Add(0.5);

            for (int s = 0, i = 3; s <= segments; s++, i += 3)
            {
                double segment = thetaStart + s / segments * thetaLength;

                // vertex
                vertex.x = radius * SM.Cos(segment);
                vertex.y = radius * SM.Sin(segment);

                vertices.Add(vertex.x); vertices.Add(vertex.y); vertices.Add(vertex.z);

                // normal
                normals.Add(0); normals.Add(0); normals.Add(1);

                // uvs
                uv.x = (vertices[i] / radius + 1) / 2;
                uv.y = (vertices[i + 1] / radius + 1) / 2;

                uvs.Add(uv.x); uvs.Add(uv.y);
            }

            // indices
            for (int i = 1; i <= segments; i++)
            {
                indices.Add(i); indices.Add(i + 1); indices.Add(0);
            }

            // build geometry
            setIndex(indices);
            setAttribute("position", new Float32BufferAttribute(vertices, 3));
            setAttribute("normal", new Float32BufferAttribute(normals, 3));
            setAttribute("uv", new Float32BufferAttribute(uvs, 2));
        }
        public override BufferGeometry clone() { return clonePlain(); }
    }

    public class RingGeometry : BufferGeometry
    {
        public RingGeometry(double innerRadius = 0.5, double outerRadius = 1, double thetaSegments = 32, double phiSegments = 1, double thetaStart = 0, double thetaLength = SM.PI * 2)
        {
            type = "RingGeometry";

            thetaSegments = SM.Max(3, thetaSegments);
            phiSegments = SM.Max(1, phiSegments);

            // buffers
            var indices = new List<int>();
            var vertices = new List<double>();
            var normals = new List<double>();
            var uvs = new List<double>();

            // some helper variables
            double radius = innerRadius;
            double radiusStep = ((outerRadius - innerRadius) / phiSegments);
            var vertex = new Vector3();
            var uv = new Vector2();

            // generate vertices, normals and uvs
            for (int j = 0; j <= phiSegments; j++)
            {
                for (int i = 0; i <= thetaSegments; i++)
                {
                    // values are generate from the inside of the ring to the outside
                    double segment = thetaStart + i / thetaSegments * thetaLength;

                    // vertex
                    vertex.x = radius * SM.Cos(segment);
                    vertex.y = radius * SM.Sin(segment);

                    vertices.Add(vertex.x); vertices.Add(vertex.y); vertices.Add(vertex.z);

                    // normal
                    normals.Add(0); normals.Add(0); normals.Add(1);

                    // uv
                    uv.x = (vertex.x / outerRadius + 1) / 2;
                    uv.y = (vertex.y / outerRadius + 1) / 2;

                    uvs.Add(uv.x); uvs.Add(uv.y);
                }

                // increase the radius for next row of vertices
                radius += radiusStep;
            }

            // indices
            for (int j = 0; j < phiSegments; j++)
            {
                double thetaSegmentLevel = j * (thetaSegments + 1);
                for (int i = 0; i < thetaSegments; i++)
                {
                    double segment = i + thetaSegmentLevel;

                    int a = (int)segment;
                    int b = (int)(segment + thetaSegments + 1);
                    int c = (int)(segment + thetaSegments + 2);
                    int d = (int)(segment + 1);

                    // faces
                    indices.Add(a); indices.Add(b); indices.Add(d);
                    indices.Add(b); indices.Add(c); indices.Add(d);
                }
            }

            // build geometry
            setIndex(indices);
            setAttribute("position", new Float32BufferAttribute(vertices, 3));
            setAttribute("normal", new Float32BufferAttribute(normals, 3));
            setAttribute("uv", new Float32BufferAttribute(uvs, 2));
        }
        public override BufferGeometry clone() { return clonePlain(); }
    }

    public class CylinderGeometry : BufferGeometry
    {
        public CylinderGeometry(double radiusTop = 1, double radiusBottom = 1, double height = 1, double radialSegments = 32, double heightSegments = 1, bool openEnded = false, double thetaStart = 0, double thetaLength = SM.PI * 2)
        {
            type = "CylinderGeometry";

            int iRadialSegments = (int)SM.Floor(radialSegments);
            int iHeightSegments = (int)SM.Floor(heightSegments);

            // buffers
            var indices = new List<int>();
            var vertices = new List<double>();
            var normals = new List<double>();
            var uvs = new List<double>();

            // helper variables
            int index = 0;
            var indexArray = new List<List<int>>();
            double halfHeight = height / 2;
            int groupStart = 0;

            void generateTorso()
            {
                var normal = new Vector3();
                var vertex = new Vector3();

                int groupCount = 0;

                // this will be used to calculate the normal
                double slope = (radiusBottom - radiusTop) / height;

                // generate vertices, normals and uvs
                for (int y = 0; y <= iHeightSegments; y++)
                {
                    var indexRow = new List<int>();

                    double v = (double)y / iHeightSegments;

                    // calculate the radius of the current row
                    double radius = v * (radiusBottom - radiusTop) + radiusTop;

                    for (int x = 0; x <= iRadialSegments; x++)
                    {
                        double u = (double)x / iRadialSegments;

                        double theta = u * thetaLength + thetaStart;

                        double sinTheta = SM.Sin(theta);
                        double cosTheta = SM.Cos(theta);

                        // vertex
                        vertex.x = radius * sinTheta;
                        vertex.y = -v * height + halfHeight;
                        vertex.z = radius * cosTheta;
                        vertices.Add(vertex.x); vertices.Add(vertex.y); vertices.Add(vertex.z);

                        // normal
                        normal.set(sinTheta, slope, cosTheta).normalize();
                        normals.Add(normal.x); normals.Add(normal.y); normals.Add(normal.z);

                        // uv
                        uvs.Add(u); uvs.Add(1 - v);

                        // save index of vertex in respective row
                        indexRow.Add(index++);
                    }

                    // now save vertices of the row in our index array
                    indexArray.Add(indexRow);
                }

                // generate indices
                for (int x = 0; x < iRadialSegments; x++)
                {
                    for (int y = 0; y < iHeightSegments; y++)
                    {
                        // we use the index array to access the correct indices
                        int a = indexArray[y][x];
                        int b = indexArray[y + 1][x];
                        int c = indexArray[y + 1][x + 1];
                        int d = indexArray[y][x + 1];

                        // faces
                        if (radiusTop > 0 || y != 0)
                        {
                            indices.Add(a); indices.Add(b); indices.Add(d);
                            groupCount += 3;
                        }

                        if (radiusBottom > 0 || y != iHeightSegments - 1)
                        {
                            indices.Add(b); indices.Add(c); indices.Add(d);
                            groupCount += 3;
                        }
                    }
                }

                // add a group to the geometry. this will ensure multi material support
                addGroup(groupStart, groupCount, 0);

                // calculate new start value for groups
                groupStart += groupCount;
            }

            void generateCap(bool top)
            {
                // save the index of the first center vertex
                int centerIndexStart = index;

                var uv = new Vector2();
                var vertex = new Vector3();

                int groupCount = 0;

                double radius = (top == true) ? radiusTop : radiusBottom;
                double sign = (top == true) ? 1 : -1;

                // first we generate the center vertex data of the cap.
                // because the geometry needs one set of uvs per face,
                // we must generate a center vertex per face/segment
                for (int x = 1; x <= iRadialSegments; x++)
                {
                    // vertex
                    vertices.Add(0); vertices.Add(halfHeight * sign); vertices.Add(0);

                    // normal
                    normals.Add(0); normals.Add(sign); normals.Add(0);

                    // uv
                    uvs.Add(0.5); uvs.Add(0.5);

                    // increase index
                    index++;
                }

                // save the index of the last center vertex
                int centerIndexEnd = index;

                // now we generate the surrounding vertices, normals and uvs
                for (int x = 0; x <= iRadialSegments; x++)
                {
                    double u = (double)x / iRadialSegments;
                    double theta = u * thetaLength + thetaStart;

                    double cosTheta = SM.Cos(theta);
                    double sinTheta = SM.Sin(theta);

                    // vertex
                    vertex.x = radius * sinTheta;
                    vertex.y = halfHeight * sign;
                    vertex.z = radius * cosTheta;
                    vertices.Add(vertex.x); vertices.Add(vertex.y); vertices.Add(vertex.z);

                    // normal
                    normals.Add(0); normals.Add(sign); normals.Add(0);

                    // uv
                    uv.x = (cosTheta * 0.5) + 0.5;
                    uv.y = (sinTheta * 0.5 * sign) + 0.5;
                    uvs.Add(uv.x); uvs.Add(uv.y);

                    // increase index
                    index++;
                }

                // generate indices
                for (int x = 0; x < iRadialSegments; x++)
                {
                    int c = centerIndexStart + x;
                    int i = centerIndexEnd + x;

                    if (top == true)
                    {
                        // face top
                        indices.Add(i); indices.Add(i + 1); indices.Add(c);
                    }
                    else
                    {
                        // face bottom
                        indices.Add(i + 1); indices.Add(i); indices.Add(c);
                    }

                    groupCount += 3;
                }

                // add a group to the geometry. this will ensure multi material support
                addGroup(groupStart, groupCount, top == true ? 1 : 2);

                // calculate new start value for groups
                groupStart += groupCount;
            }

            // generate geometry
            generateTorso();

            if (openEnded == false)
            {
                if (radiusTop > 0) generateCap(true);
                if (radiusBottom > 0) generateCap(false);
            }

            // build geometry
            setIndex(indices);
            setAttribute("position", new Float32BufferAttribute(vertices, 3));
            setAttribute("normal", new Float32BufferAttribute(normals, 3));
            setAttribute("uv", new Float32BufferAttribute(uvs, 2));
        }
        public override BufferGeometry clone() { return clonePlain(); }
    }

    public class ConeGeometry : CylinderGeometry
    {
        public ConeGeometry(double radius = 1, double height = 1, double radialSegments = 32, double heightSegments = 1, bool openEnded = false, double thetaStart = 0, double thetaLength = SM.PI * 2)
            : base(0, radius, height, radialSegments, heightSegments, openEnded, thetaStart, thetaLength)
        {
            type = "ConeGeometry";
        }
    }

    public class SphereGeometry : BufferGeometry
    {
        public SphereGeometry(double radius = 1, double widthSegments = 32, double heightSegments = 16, double phiStart = 0, double phiLength = SM.PI * 2, double thetaStart = 0, double thetaLength = SM.PI)
        {
            type = "SphereGeometry";

            int iWidthSegments = (int)SM.Max(3, SM.Floor(widthSegments));
            int iHeightSegments = (int)SM.Max(2, SM.Floor(heightSegments));

            double thetaEnd = SM.Min(thetaStart + thetaLength, SM.PI);

            int index = 0;
            var grid = new List<List<int>>();

            var vertex = new Vector3();
            var normal = new Vector3();

            // buffers
            var indices = new List<int>();
            var vertices = new List<double>();
            var normals = new List<double>();
            var uvs = new List<double>();

            // generate vertices, normals and uvs
            for (int iy = 0; iy <= iHeightSegments; iy++)
            {
                var verticesRow = new List<int>();

                double v = (double)iy / iHeightSegments;

                // special case for the poles
                double uOffset = 0;

                if (iy == 0 && thetaStart == 0)
                {
                    uOffset = 0.5 / iWidthSegments;
                }
                else if (iy == iHeightSegments && thetaEnd == SM.PI)
                {
                    uOffset = -0.5 / iWidthSegments;
                }

                for (int ix = 0; ix <= iWidthSegments; ix++)
                {
                    double u = (double)ix / iWidthSegments;

                    // vertex
                    vertex.x = -radius * SM.Cos(phiStart + u * phiLength) * SM.Sin(thetaStart + v * thetaLength);
                    vertex.y = radius * SM.Cos(thetaStart + v * thetaLength);
                    vertex.z = radius * SM.Sin(phiStart + u * phiLength) * SM.Sin(thetaStart + v * thetaLength);

                    vertices.Add(vertex.x); vertices.Add(vertex.y); vertices.Add(vertex.z);

                    // normal
                    normal.copy(vertex).normalize();
                    normals.Add(normal.x); normals.Add(normal.y); normals.Add(normal.z);

                    // uv
                    uvs.Add(u + uOffset); uvs.Add(1 - v);

                    verticesRow.Add(index++);
                }

                grid.Add(verticesRow);
            }

            // indices
            for (int iy = 0; iy < iHeightSegments; iy++)
            {
                for (int ix = 0; ix < iWidthSegments; ix++)
                {
                    int a = grid[iy][ix + 1];
                    int b = grid[iy][ix];
                    int c = grid[iy + 1][ix];
                    int d = grid[iy + 1][ix + 1];

                    if (iy != 0 || thetaStart > 0) { indices.Add(a); indices.Add(b); indices.Add(d); }
                    if (iy != iHeightSegments - 1 || thetaEnd < SM.PI) { indices.Add(b); indices.Add(c); indices.Add(d); }
                }
            }

            // build geometry
            setIndex(indices);
            setAttribute("position", new Float32BufferAttribute(vertices, 3));
            setAttribute("normal", new Float32BufferAttribute(normals, 3));
            setAttribute("uv", new Float32BufferAttribute(uvs, 2));
        }
        public override BufferGeometry clone() { return clonePlain(); }
    }

    public class TorusGeometry : BufferGeometry
    {
        public TorusGeometry(double radius = 1, double tube = 0.4, double radialSegments = 12, double tubularSegments = 48, double arc = SM.PI * 2)
        {
            type = "TorusGeometry";

            int iRadialSegments = (int)SM.Floor(radialSegments);
            int iTubularSegments = (int)SM.Floor(tubularSegments);

            // buffers
            var indices = new List<int>();
            var vertices = new List<double>();
            var normals = new List<double>();
            var uvs = new List<double>();

            // helper variables
            var center = new Vector3();
            var vertex = new Vector3();
            var normal = new Vector3();

            // generate vertices, normals and uvs
            for (int j = 0; j <= iRadialSegments; j++)
            {
                for (int i = 0; i <= iTubularSegments; i++)
                {
                    double u = (double)i / iTubularSegments * arc;
                    double v = (double)j / iRadialSegments * SM.PI * 2;

                    // vertex
                    vertex.x = (radius + tube * SM.Cos(v)) * SM.Cos(u);
                    vertex.y = (radius + tube * SM.Cos(v)) * SM.Sin(u);
                    vertex.z = tube * SM.Sin(v);

                    vertices.Add(vertex.x); vertices.Add(vertex.y); vertices.Add(vertex.z);

                    // normal
                    center.x = radius * SM.Cos(u);
                    center.y = radius * SM.Sin(u);
                    normal.subVectors(vertex, center).normalize();

                    normals.Add(normal.x); normals.Add(normal.y); normals.Add(normal.z);

                    // uv
                    uvs.Add((double)i / iTubularSegments);
                    uvs.Add((double)j / iRadialSegments);
                }
            }

            // generate indices
            for (int j = 1; j <= iRadialSegments; j++)
            {
                for (int i = 1; i <= iTubularSegments; i++)
                {
                    // indices
                    int a = (iTubularSegments + 1) * j + i - 1;
                    int b = (iTubularSegments + 1) * (j - 1) + i - 1;
                    int c = (iTubularSegments + 1) * (j - 1) + i;
                    int d = (iTubularSegments + 1) * j + i;

                    // faces
                    indices.Add(a); indices.Add(b); indices.Add(d);
                    indices.Add(b); indices.Add(c); indices.Add(d);
                }
            }

            // build geometry
            setIndex(indices);
            setAttribute("position", new Float32BufferAttribute(vertices, 3));
            setAttribute("normal", new Float32BufferAttribute(normals, 3));
            setAttribute("uv", new Float32BufferAttribute(uvs, 2));
        }
        public override BufferGeometry clone() { return clonePlain(); }
    }

    /// <summary>The r180 capsule: (radius, height, capSegments, radialSegments, heightSegments).</summary>
    public class CapsuleGeometry : BufferGeometry
    {
        public CapsuleGeometry(double radius = 1, double height = 1, double capSegments = 4, double radialSegments = 8, double heightSegments = 1)
        {
            type = "CapsuleGeometry";

            height = SM.Max(0, height);
            int iCapSegments = (int)SM.Max(1, SM.Floor(capSegments));
            int iRadialSegments = (int)SM.Max(3, SM.Floor(radialSegments));
            int iHeightSegments = (int)SM.Max(1, SM.Floor(heightSegments));

            // buffers
            var indices = new List<int>();
            var vertices = new List<double>();
            var normals = new List<double>();
            var uvs = new List<double>();

            // helper variables
            double halfHeight = height / 2;
            double capArcLength = (SM.PI / 2) * radius;
            double cylinderPartLength = height;
            double totalArcLength = 2 * capArcLength + cylinderPartLength;

            int numVerticalSegments = iCapSegments * 2 + iHeightSegments;
            int verticesPerRow = iRadialSegments + 1;

            var normal = new Vector3();
            var vertex = new Vector3();

            // generate vertices, normals, and uvs
            for (int iy = 0; iy <= numVerticalSegments; iy++)
            {
                double currentArcLength = 0;
                double profileY = 0;
                double profileRadius = 0;
                double normalYComponent = 0;

                if (iy <= iCapSegments)
                {
                    // bottom cap
                    double segmentProgress = (double)iy / iCapSegments;
                    double angle = (segmentProgress * SM.PI) / 2;
                    profileY = -halfHeight - radius * SM.Cos(angle);
                    profileRadius = radius * SM.Sin(angle);
                    normalYComponent = -radius * SM.Cos(angle);
                    currentArcLength = segmentProgress * capArcLength;
                }
                else if (iy <= iCapSegments + iHeightSegments)
                {
                    // middle section
                    double segmentProgress = (double)(iy - iCapSegments) / iHeightSegments;
                    profileY = -halfHeight + segmentProgress * height;
                    profileRadius = radius;
                    normalYComponent = 0;
                    currentArcLength = capArcLength + segmentProgress * cylinderPartLength;
                }
                else
                {
                    // top cap
                    double segmentProgress = (double)(iy - iCapSegments - iHeightSegments) / iCapSegments;
                    double angle = (segmentProgress * SM.PI) / 2;
                    profileY = halfHeight + radius * SM.Sin(angle);
                    profileRadius = radius * SM.Cos(angle);
                    normalYComponent = radius * SM.Sin(angle);
                    currentArcLength = capArcLength + cylinderPartLength + segmentProgress * capArcLength;
                }

                double v = SM.Max(0, SM.Min(1, currentArcLength / totalArcLength));

                // special case for the poles
                double uOffset = 0;

                if (iy == 0)
                {
                    uOffset = 0.5 / iRadialSegments;
                }
                else if (iy == numVerticalSegments)
                {
                    uOffset = -0.5 / iRadialSegments;
                }

                for (int ix = 0; ix <= iRadialSegments; ix++)
                {
                    double u = (double)ix / iRadialSegments;
                    double theta = u * SM.PI * 2;

                    double sinTheta = SM.Sin(theta);
                    double cosTheta = SM.Cos(theta);

                    // vertex
                    vertex.x = -profileRadius * cosTheta;
                    vertex.y = profileY;
                    vertex.z = profileRadius * sinTheta;
                    vertices.Add(vertex.x); vertices.Add(vertex.y); vertices.Add(vertex.z);

                    // normal
                    normal.set(-profileRadius * cosTheta, normalYComponent, profileRadius * sinTheta);
                    normal.normalize();
                    normals.Add(normal.x); normals.Add(normal.y); normals.Add(normal.z);

                    // uv
                    uvs.Add(u + uOffset); uvs.Add(v);
                }

                if (iy > 0)
                {
                    int prevIndexRow = (iy - 1) * verticesPerRow;
                    for (int ix = 0; ix < iRadialSegments; ix++)
                    {
                        int i1 = prevIndexRow + ix;
                        int i2 = prevIndexRow + ix + 1;
                        int i3 = iy * verticesPerRow + ix;
                        int i4 = iy * verticesPerRow + ix + 1;

                        indices.Add(i1); indices.Add(i2); indices.Add(i3);
                        indices.Add(i2); indices.Add(i4); indices.Add(i3);
                    }
                }
            }

            // build geometry
            setIndex(indices);
            setAttribute("position", new Float32BufferAttribute(vertices, 3));
            setAttribute("normal", new Float32BufferAttribute(normals, 3));
            setAttribute("uv", new Float32BufferAttribute(uvs, 2));
        }
        public override BufferGeometry clone() { return clonePlain(); }
    }
}
