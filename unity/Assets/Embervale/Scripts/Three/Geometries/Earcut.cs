// three.js r180 Earcut (mapbox/earcut 3.0.1, three/src/extras/lib/earcut.js) and ShapeUtils in C#.
// Ported line by line: the triangles come out in the same order as in three.js.
// Pure C#: nothing from UnityEngine in this file.
using System;
using System.Collections.Generic;
using SM = System.Math;

public static partial class THREE
{
    public static class Earcut
    {
        /// <summary>Triangulates a polygon given as flat x,y pairs. Returns vertex indices, three per triangle.</summary>
        public static List<int> triangulate(IList<double> data, IList<int> holeIndices = null, int dim = 2)
        {
            return earcut(data, holeIndices, dim);
        }

        class Node
        {
            public int i; // vertex index in coordinates array
            public double x, y; // vertex coordinates
            public Node prev, next; // previous and next vertex nodes in a polygon ring
            public int z; // z-order curve value
            public Node prevZ, nextZ; // previous and next nodes in z-order
            public bool steiner; // indicates whether this is a steiner point
        }

        static List<int> earcut(IList<double> data, IList<int> holeIndices, int dim = 2)
        {
            bool hasHoles = holeIndices != null && holeIndices.Count > 0;
            int outerLen = hasHoles ? holeIndices[0] * dim : data.Count;
            Node outerNode = linkedList(data, 0, outerLen, dim, true);
            var triangles = new List<int>();

            if (outerNode == null || outerNode.next == outerNode.prev) return triangles;

            double minX = 0, minY = 0, invSize = 0; // invSize 0 = "no z-order hash" (undefined in the JS)

            if (hasHoles) outerNode = eliminateHoles(data, holeIndices, outerNode, dim);

            // if the shape is not too simple, we'll use z-order curve hash later; calculate polygon bbox
            if (data.Count > 80 * dim)
            {
                minX = double.PositiveInfinity;
                minY = double.PositiveInfinity;
                double maxX = double.NegativeInfinity;
                double maxY = double.NegativeInfinity;

                for (int i = dim; i < outerLen; i += dim)
                {
                    double x = data[i];
                    double y = data[i + 1];
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }

                // minX, minY and invSize are later used to transform coords into integers for z-order calculation
                invSize = SM.Max(maxX - minX, maxY - minY);
                invSize = invSize != 0 ? 32767 / invSize : 0;
            }

            earcutLinked(outerNode, triangles, dim, minX, minY, invSize, 0);

            return triangles;
        }

        // JS truthiness of a number: not 0 and not NaN
        static bool truthy(double v) { return v != 0 && !double.IsNaN(v); }

        // create a circular doubly linked list from polygon points in the specified winding order
        static Node linkedList(IList<double> data, int start, int end, int dim, bool clockwise)
        {
            Node last = null;

            if (clockwise == (signedArea(data, start, end, dim) > 0))
            {
                for (int i = start; i < end; i += dim) last = insertNode(i / dim, data[i], data[i + 1], last);
            }
            else
            {
                for (int i = end - dim; i >= start; i -= dim) last = insertNode(i / dim, data[i], data[i + 1], last);
            }

            if (last != null && equals(last, last.next))
            {
                removeNode(last);
                last = last.next;
            }

            return last;
        }

        // eliminate colinear or duplicate points
        static Node filterPoints(Node start, Node end = null)
        {
            if (start == null) return start;
            if (end == null) end = start;

            Node p = start;
            bool again;
            do
            {
                again = false;

                if (!p.steiner && (equals(p, p.next) || area(p.prev, p, p.next) == 0))
                {
                    removeNode(p);
                    p = end = p.prev;
                    if (p == p.next) break;
                    again = true;
                }
                else
                {
                    p = p.next;
                }
            } while (again || p != end);

            return end;
        }

        // main ear slicing loop which triangulates a polygon (given as a linked list)
        static void earcutLinked(Node ear, List<int> triangles, int dim, double minX, double minY, double invSize, int pass)
        {
            if (ear == null) return;

            // interlink polygon nodes in z-order
            if (pass == 0 && truthy(invSize)) indexCurve(ear, minX, minY, invSize);

            Node stop = ear;

            // iterate through ears, slicing them one by one
            while (ear.prev != ear.next)
            {
                Node prev = ear.prev;
                Node next = ear.next;

                if (truthy(invSize) ? isEarHashed(ear, minX, minY, invSize) : isEar(ear))
                {
                    triangles.Add(prev.i); triangles.Add(ear.i); triangles.Add(next.i); // cut off the triangle

                    removeNode(ear);

                    // skipping the next vertex leads to less sliver triangles
                    ear = next.next;
                    stop = next.next;

                    continue;
                }

                ear = next;

                // if we looped through the whole remaining polygon and can't find any more ears
                if (ear == stop)
                {
                    // try filtering points and slicing again
                    if (pass == 0)
                    {
                        earcutLinked(filterPoints(ear), triangles, dim, minX, minY, invSize, 1);

                        // if this didn't work, try curing all small self-intersections locally
                    }
                    else if (pass == 1)
                    {
                        ear = cureLocalIntersections(filterPoints(ear), triangles);
                        earcutLinked(ear, triangles, dim, minX, minY, invSize, 2);

                        // as a last resort, try splitting the remaining polygon into two
                    }
                    else if (pass == 2)
                    {
                        splitEarcut(ear, triangles, dim, minX, minY, invSize);
                    }

                    break;
                }
            }
        }

        static double min3(double a, double b, double c) { return SM.Min(a, SM.Min(b, c)); }
        static double max3(double a, double b, double c) { return SM.Max(a, SM.Max(b, c)); }

        // check whether a polygon node forms a valid ear with adjacent nodes
        static bool isEar(Node ear)
        {
            Node a = ear.prev,
                b = ear,
                c = ear.next;

            if (area(a, b, c) >= 0) return false; // reflex, can't be an ear

            // now make sure we don't have other points inside the potential ear
            double ax = a.x, bx = b.x, cx = c.x, ay = a.y, by = b.y, cy = c.y;

            // triangle bbox
            double x0 = min3(ax, bx, cx),
                y0 = min3(ay, by, cy),
                x1 = max3(ax, bx, cx),
                y1 = max3(ay, by, cy);

            Node p = c.next;
            while (p != a)
            {
                if (p.x >= x0 && p.x <= x1 && p.y >= y0 && p.y <= y1 &&
                    pointInTriangleExceptFirst(ax, ay, bx, by, cx, cy, p.x, p.y) &&
                    area(p.prev, p, p.next) >= 0) return false;
                p = p.next;
            }

            return true;
        }

        static bool isEarHashed(Node ear, double minX, double minY, double invSize)
        {
            Node a = ear.prev,
                b = ear,
                c = ear.next;

            if (area(a, b, c) >= 0) return false; // reflex, can't be an ear

            double ax = a.x, bx = b.x, cx = c.x, ay = a.y, by = b.y, cy = c.y;

            // triangle bbox
            double x0 = min3(ax, bx, cx),
                y0 = min3(ay, by, cy),
                x1 = max3(ax, bx, cx),
                y1 = max3(ay, by, cy);

            // z-order range for the current triangle bbox;
            int minZ = zOrder(x0, y0, minX, minY, invSize),
                maxZ = zOrder(x1, y1, minX, minY, invSize);

            Node p = ear.prevZ,
                n = ear.nextZ;

            // look for points inside the triangle in both directions
            while (p != null && p.z >= minZ && n != null && n.z <= maxZ)
            {
                if (p.x >= x0 && p.x <= x1 && p.y >= y0 && p.y <= y1 && p != a && p != c &&
                    pointInTriangleExceptFirst(ax, ay, bx, by, cx, cy, p.x, p.y) && area(p.prev, p, p.next) >= 0) return false;
                p = p.prevZ;

                if (n.x >= x0 && n.x <= x1 && n.y >= y0 && n.y <= y1 && n != a && n != c &&
                    pointInTriangleExceptFirst(ax, ay, bx, by, cx, cy, n.x, n.y) && area(n.prev, n, n.next) >= 0) return false;
                n = n.nextZ;
            }

            // look for remaining points in decreasing z-order
            while (p != null && p.z >= minZ)
            {
                if (p.x >= x0 && p.x <= x1 && p.y >= y0 && p.y <= y1 && p != a && p != c &&
                    pointInTriangleExceptFirst(ax, ay, bx, by, cx, cy, p.x, p.y) && area(p.prev, p, p.next) >= 0) return false;
                p = p.prevZ;
            }

            // look for remaining points in increasing z-order
            while (n != null && n.z <= maxZ)
            {
                if (n.x >= x0 && n.x <= x1 && n.y >= y0 && n.y <= y1 && n != a && n != c &&
                    pointInTriangleExceptFirst(ax, ay, bx, by, cx, cy, n.x, n.y) && area(n.prev, n, n.next) >= 0) return false;
                n = n.nextZ;
            }

            return true;
        }

        // go through all polygon nodes and cure small local self-intersections
        static Node cureLocalIntersections(Node start, List<int> triangles)
        {
            Node p = start;
            do
            {
                Node a = p.prev,
                    b = p.next.next;

                if (!equals(a, b) && intersects(a, p, p.next, b) && locallyInside(a, b) && locallyInside(b, a))
                {
                    triangles.Add(a.i); triangles.Add(p.i); triangles.Add(b.i);

                    // remove two nodes involved
                    removeNode(p);
                    removeNode(p.next);

                    p = start = b;
                }
                p = p.next;
            } while (p != start);

            return filterPoints(p);
        }

        // try splitting polygon into two and triangulate them independently
        static void splitEarcut(Node start, List<int> triangles, int dim, double minX, double minY, double invSize)
        {
            // look for a valid diagonal that divides the polygon into two
            Node a = start;
            do
            {
                Node b = a.next.next;
                while (b != a.prev)
                {
                    if (a.i != b.i && isValidDiagonal(a, b))
                    {
                        // split the polygon in two by the diagonal
                        Node c = splitPolygon(a, b);

                        // filter colinear points around the cuts
                        a = filterPoints(a, a.next);
                        c = filterPoints(c, c.next);

                        // run earcut on each half
                        earcutLinked(a, triangles, dim, minX, minY, invSize, 0);
                        earcutLinked(c, triangles, dim, minX, minY, invSize, 0);
                        return;
                    }
                    b = b.next;
                }
                a = a.next;
            } while (a != start);
        }

        // link every hole into the outer loop, producing a single-ring polygon without holes
        static Node eliminateHoles(IList<double> data, IList<int> holeIndices, Node outerNode, int dim)
        {
            var queue = new List<Node>();

            for (int i = 0, len = holeIndices.Count; i < len; i++)
            {
                int start = holeIndices[i] * dim;
                int end = i < len - 1 ? holeIndices[i + 1] * dim : data.Count;
                Node list = linkedList(data, start, end, dim, false);
                if (list == list.next) list.steiner = true;
                queue.Add(getLeftmost(list));
            }

            stableSort(queue);

            // process holes from left to right
            for (int i = 0; i < queue.Count; i++)
            {
                outerNode = eliminateHole(queue[i], outerNode);
            }

            return outerNode;
        }

        // JS Array.sort is stable (and treats a NaN result as "equal"); List.Sort is not stable, so: insertion sort.
        static void stableSort(List<Node> queue)
        {
            for (int i = 1; i < queue.Count; i++)
            {
                Node x = queue[i];
                int j = i - 1;
                while (j >= 0 && compareXYSlope(queue[j], x) > 0) { queue[j + 1] = queue[j]; j--; }
                queue[j + 1] = x;
            }
        }

        static double compareXYSlope(Node a, Node b)
        {
            double result = a.x - b.x;
            // when the left-most point of 2 holes meet at a vertex, sort the holes counterclockwise so that when we find
            // the bridge to the outer shell is always the point that they meet at.
            if (result == 0)
            {
                result = a.y - b.y;
                if (result == 0)
                {
                    double aSlope = (a.next.y - a.y) / (a.next.x - a.x);
                    double bSlope = (b.next.y - b.y) / (b.next.x - b.x);
                    result = aSlope - bSlope;
                }
            }
            return result;
        }

        // find a bridge between vertices that connects hole with an outer ring and and link it
        static Node eliminateHole(Node hole, Node outerNode)
        {
            Node bridge = findHoleBridge(hole, outerNode);
            if (bridge == null)
            {
                return outerNode;
            }

            Node bridgeReverse = splitPolygon(bridge, hole);

            // filter collinear points around the cuts
            filterPoints(bridgeReverse, bridgeReverse.next);
            return filterPoints(bridge, bridge.next);
        }

        // David Eberly's algorithm for finding a bridge between hole and outer polygon
        static Node findHoleBridge(Node hole, Node outerNode)
        {
            Node p = outerNode;
            double hx = hole.x;
            double hy = hole.y;
            double qx = double.NegativeInfinity;
            Node m = null;

            // find a segment intersected by a ray from the hole's leftmost point to the left;
            // segment's endpoint with lesser x will be potential connection point
            // unless they intersect at a vertex, then choose the vertex
            if (equals(hole, p)) return p;
            do
            {
                if (equals(hole, p.next)) return p.next;
                else if (hy <= p.y && hy >= p.next.y && p.next.y != p.y)
                {
                    double x = p.x + (hy - p.y) * (p.next.x - p.x) / (p.next.y - p.y);
                    if (x <= hx && x > qx)
                    {
                        qx = x;
                        m = p.x < p.next.x ? p : p.next;
                        if (x == hx) return m; // hole touches outer segment; pick leftmost endpoint
                    }
                }
                p = p.next;
            } while (p != outerNode);

            if (m == null) return null;

            // look for points inside the triangle of hole point, segment intersection and endpoint;
            // if there are no points found, we have a valid connection;
            // otherwise choose the point of the minimum angle with the ray as connection point

            Node stop = m;
            double mx = m.x;
            double my = m.y;
            double tanMin = double.PositiveInfinity;

            p = m;

            do
            {
                if (hx >= p.x && p.x >= mx && hx != p.x &&
                        pointInTriangle(hy < my ? hx : qx, hy, mx, my, hy < my ? qx : hx, hy, p.x, p.y))
                {
                    double tan = SM.Abs(hy - p.y) / (hx - p.x); // tangential

                    if (locallyInside(p, hole) &&
                        (tan < tanMin || (tan == tanMin && (p.x > m.x || (p.x == m.x && sectorContainsSector(m, p))))))
                    {
                        m = p;
                        tanMin = tan;
                    }
                }

                p = p.next;
            } while (p != stop);

            return m;
        }

        // whether sector in vertex m contains sector in vertex p in the same coordinates
        static bool sectorContainsSector(Node m, Node p)
        {
            return area(m.prev, m, p.prev) < 0 && area(p.next, m, m.next) < 0;
        }

        // interlink polygon nodes in z-order
        static void indexCurve(Node start, double minX, double minY, double invSize)
        {
            Node p = start;
            do
            {
                if (p.z == 0) p.z = zOrder(p.x, p.y, minX, minY, invSize);
                p.prevZ = p.prev;
                p.nextZ = p.next;
                p = p.next;
            } while (p != start);

            p.prevZ.nextZ = null;
            p.prevZ = null;

            sortLinked(p);
        }

        // Simon Tatham's linked list merge sort algorithm
        // http://www.chiark.greenend.org.uk/~sgtatham/algorithms/listsort.html
        static Node sortLinked(Node list)
        {
            int numMerges;
            int inSize = 1;

            do
            {
                Node p = list;
                Node e;
                list = null;
                Node tail = null;
                numMerges = 0;

                while (p != null)
                {
                    numMerges++;
                    Node q = p;
                    int pSize = 0;
                    for (int i = 0; i < inSize; i++)
                    {
                        pSize++;
                        q = q.nextZ;
                        if (q == null) break;
                    }
                    int qSize = inSize;

                    while (pSize > 0 || (qSize > 0 && q != null))
                    {
                        if (pSize != 0 && (qSize == 0 || q == null || p.z <= q.z))
                        {
                            e = p;
                            p = p.nextZ;
                            pSize--;
                        }
                        else
                        {
                            e = q;
                            q = q.nextZ;
                            qSize--;
                        }

                        if (tail != null) tail.nextZ = e;
                        else list = e;

                        e.prevZ = tail;
                        tail = e;
                    }

                    p = q;
                }

                tail.nextZ = null;
                inSize *= 2;

            } while (numMerges > 1);

            return list;
        }

        // z-order of a point given coords and inverse of the longer side of data bbox
        static int zOrder(double xd, double yd, double minX, double minY, double invSize)
        {
            // coords are transformed into non-negative 15-bit integer range
            int x = toInt32((xd - minX) * invSize);
            int y = toInt32((yd - minY) * invSize);

            x = (x | (x << 8)) & 0x00FF00FF;
            x = (x | (x << 4)) & 0x0F0F0F0F;
            x = (x | (x << 2)) & 0x33333333;
            x = (x | (x << 1)) & 0x55555555;

            y = (y | (y << 8)) & 0x00FF00FF;
            y = (y | (y << 4)) & 0x0F0F0F0F;
            y = (y | (y << 2)) & 0x33333333;
            y = (y | (y << 1)) & 0x55555555;

            return x | (y << 1);
        }

        // JS `v | 0`
        static int toInt32(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return 0;
            return unchecked((int)(long)v);
        }

        // find the leftmost node of a polygon ring
        static Node getLeftmost(Node start)
        {
            Node p = start,
                leftmost = start;
            do
            {
                if (p.x < leftmost.x || (p.x == leftmost.x && p.y < leftmost.y)) leftmost = p;
                p = p.next;
            } while (p != start);

            return leftmost;
        }

        // check if a point lies within a convex triangle
        static bool pointInTriangle(double ax, double ay, double bx, double by, double cx, double cy, double px, double py)
        {
            return (cx - px) * (ay - py) >= (ax - px) * (cy - py) &&
                   (ax - px) * (by - py) >= (bx - px) * (ay - py) &&
                   (bx - px) * (cy - py) >= (cx - px) * (by - py);
        }

        // check if a point lies within a convex triangle but false if its equal to the first point of the triangle
        static bool pointInTriangleExceptFirst(double ax, double ay, double bx, double by, double cx, double cy, double px, double py)
        {
            return !(ax == px && ay == py) && pointInTriangle(ax, ay, bx, by, cx, cy, px, py);
        }

        // check if a diagonal between two polygon nodes is valid (lies in polygon interior)
        static bool isValidDiagonal(Node a, Node b)
        {
            return a.next.i != b.i && a.prev.i != b.i && !intersectsPolygon(a, b) && // doesn't intersect other edges
                   ((locallyInside(a, b) && locallyInside(b, a) && middleInside(a, b) && // locally visible
                    (truthy(area(a.prev, a, b.prev)) || truthy(area(a, b.prev, b)))) || // does not create opposite-facing sectors
                    (equals(a, b) && area(a.prev, a, a.next) > 0 && area(b.prev, b, b.next) > 0)); // special zero-length case
        }

        // signed area of a triangle
        static double area(Node p, Node q, Node r)
        {
            return (q.y - p.y) * (r.x - q.x) - (q.x - p.x) * (r.y - q.y);
        }

        // check if two points are equal
        static bool equals(Node p1, Node p2)
        {
            return p1.x == p2.x && p1.y == p2.y;
        }

        // check if two segments intersect
        static bool intersects(Node p1, Node q1, Node p2, Node q2)
        {
            int o1 = sign(area(p1, q1, p2));
            int o2 = sign(area(p1, q1, q2));
            int o3 = sign(area(p2, q2, p1));
            int o4 = sign(area(p2, q2, q1));

            if (o1 != o2 && o3 != o4) return true; // general case

            if (o1 == 0 && onSegment(p1, p2, q1)) return true; // p1, q1 and p2 are collinear and p2 lies on p1q1
            if (o2 == 0 && onSegment(p1, q2, q1)) return true; // p1, q1 and q2 are collinear and q2 lies on p1q1
            if (o3 == 0 && onSegment(p2, p1, q2)) return true; // p2, q2 and p1 are collinear and p1 lies on p2q2
            if (o4 == 0 && onSegment(p2, q1, q2)) return true; // p2, q2 and q1 are collinear and q1 lies on p2q2

            return false;
        }

        // for collinear points p, q, r, check if point q lies on segment pr
        static bool onSegment(Node p, Node q, Node r)
        {
            return q.x <= SM.Max(p.x, r.x) && q.x >= SM.Min(p.x, r.x) && q.y <= SM.Max(p.y, r.y) && q.y >= SM.Min(p.y, r.y);
        }

        static int sign(double num)
        {
            return num > 0 ? 1 : num < 0 ? -1 : 0;
        }

        // check if a polygon diagonal intersects any polygon segments
        static bool intersectsPolygon(Node a, Node b)
        {
            Node p = a;
            do
            {
                if (p.i != a.i && p.next.i != a.i && p.i != b.i && p.next.i != b.i &&
                        intersects(p, p.next, a, b)) return true;
                p = p.next;
            } while (p != a);

            return false;
        }

        // check if a polygon diagonal is locally inside the polygon
        static bool locallyInside(Node a, Node b)
        {
            return area(a.prev, a, a.next) < 0 ?
                area(a, b, a.next) >= 0 && area(a, a.prev, b) >= 0 :
                area(a, b, a.prev) < 0 || area(a, a.next, b) < 0;
        }

        // check if the middle point of a polygon diagonal is inside the polygon
        static bool middleInside(Node a, Node b)
        {
            Node p = a;
            bool inside = false;
            double px = (a.x + b.x) / 2;
            double py = (a.y + b.y) / 2;
            do
            {
                if (((p.y > py) != (p.next.y > py)) && p.next.y != p.y &&
                        (px < (p.next.x - p.x) * (py - p.y) / (p.next.y - p.y) + p.x))
                    inside = !inside;
                p = p.next;
            } while (p != a);

            return inside;
        }

        // link two polygon vertices with a bridge; if the vertices belong to the same ring, it splits polygon into two;
        // if one belongs to the outer ring and another to a hole, it merges it into a single ring
        static Node splitPolygon(Node a, Node b)
        {
            Node a2 = createNode(a.i, a.x, a.y),
                b2 = createNode(b.i, b.x, b.y),
                an = a.next,
                bp = b.prev;

            a.next = b;
            b.prev = a;

            a2.next = an;
            an.prev = a2;

            b2.next = a2;
            a2.prev = b2;

            bp.next = b2;
            b2.prev = bp;

            return b2;
        }

        // create a node and optionally link it with previous one (in a circular doubly linked list)
        static Node insertNode(int i, double x, double y, Node last)
        {
            Node p = createNode(i, x, y);

            if (last == null)
            {
                p.prev = p;
                p.next = p;
            }
            else
            {
                p.next = last.next;
                p.prev = last;
                last.next.prev = p;
                last.next = p;
            }
            return p;
        }

        static void removeNode(Node p)
        {
            p.next.prev = p.prev;
            p.prev.next = p.next;

            if (p.prevZ != null) p.prevZ.nextZ = p.nextZ;
            if (p.nextZ != null) p.nextZ.prevZ = p.prevZ;
        }

        static Node createNode(int i, double x, double y)
        {
            return new Node { i = i, x = x, y = y };
        }

        static double signedArea(IList<double> data, int start, int end, int dim)
        {
            double sum = 0;
            for (int i = start, j = end - dim; i < end; i += dim)
            {
                sum += (data[j] - data[i]) * (data[i + 1] + data[j + 1]);
                j = i;
            }
            return sum;
        }
    }

    public static class ShapeUtils
    {
        /// <summary>Signed area of a 2D outline (positive when counter-clockwise).</summary>
        public static double area(IList<Vector2> contour)
        {
            int n = contour.Count;
            double a = 0.0;

            for (int p = n - 1, q = 0; q < n; p = q++)
            {
                a += contour[p].x * contour[q].y - contour[q].x * contour[p].y;
            }

            return a * 0.5;
        }

        public static bool isClockWise(IList<Vector2> pts)
        {
            return area(pts) < 0;
        }

        /// <summary>Triangulates an outline with holes. Each face is three indices into contour followed by the holes' points.
        /// Like three.js, it drops a closing point that repeats the first one from `contour` and from each hole.</summary>
        public static List<int[]> triangulateShape(List<Vector2> contour, List<List<Vector2>> holes)
        {
            var vertices = new List<double>(); // flat array of vertices like [ x0,y0, x1,y1, x2,y2, ... ]
            var holeIndices = new List<int>(); // array of hole indices
            var faces = new List<int[]>(); // final array of vertex indices like [ [ a,b,d ], [ b,c,d ] ]

            removeDupEndPts(contour);
            addContour(vertices, contour);

            //

            int holeIndex = contour.Count;

            for (int i = 0; i < holes.Count; i++) removeDupEndPts(holes[i]);

            for (int i = 0; i < holes.Count; i++)
            {
                holeIndices.Add(holeIndex);
                holeIndex += holes[i].Count;
                addContour(vertices, holes[i]);
            }

            //

            var triangles = Earcut.triangulate(vertices, holeIndices);

            //

            for (int i = 0; i < triangles.Count; i += 3)
            {
                faces.Add(new[] { triangles[i], triangles[i + 1], triangles[i + 2] });
            }

            return faces;
        }

        static void removeDupEndPts(List<Vector2> points)
        {
            int l = points.Count;

            if (l > 2 && points[l - 1].equals(points[0]))
            {
                points.RemoveAt(l - 1);
            }
        }

        static void addContour(List<double> vertices, List<Vector2> contour)
        {
            for (int i = 0; i < contour.Count; i++)
            {
                vertices.Add(contour[i].x);
                vertices.Add(contour[i].y);
            }
        }
    }
}
