using System.Collections.Generic;
using UnityEngine;

namespace WorldGeneration.Geology
{
    // Paths use sample coordinates, converted by the preview and the world planner.
    public static class GeologyContours
    {
        private sealed class Node
        {
            public Vector2 point;
            public float score;
            public Node first, second;
            public bool visited;

            public void Link(Node node)
            {
                if (first == null) first = node;
                else second = node;
            }
        }

        public static List<List<Vector2>> Select(GeologyMap map, float interval, float threshold,
            float minLength, float separation)
        {
            var paths = new List<(List<Vector2> points, float rank)>();
            var nodes = new Dictionary<(int edge,int level),Node>();
            var h = map.samples;
            int n = map.size;
            Node Crossing(int x, int y, bool vertical, int level)
            {
                int id = (y*n+x)*2 + (vertical ? 1 : 0);
                if (nodes.TryGetValue((id,level),out Node found)) return found;
                var a = h[x,y];
                var b = vertical ? h[x,y+1] : h[x+1,y];
                float t = Mathf.InverseLerp(a.height, b.height, map.water + level * interval);
                Node node = new()
                {
                    point = new Vector2(x,y) + t * (vertical ? Vector2.up : Vector2.right),
                    score = Mathf.Lerp(a.potential, b.potential, t)
                };
                nodes.Add((id,level),node);
                return node;
            }

            void Connect(Node a, Node b)
            {
                if (a.score < threshold || b.score < threshold) return;
                a.Link(b);
                b.Link(a);
            }

            // March only elevations crossing each cell. Share intersections by grid edge.
            for (int y = 0; y < n-1; y++)
            for (int x = 0; x < n-1; x++)
            {
                float a = h[x,y].height, b = h[x+1,y].height;
                float c = h[x+1,y+1].height, d = h[x,y+1].height;
                float low = Mathf.Min(Mathf.Min(a,b),Mathf.Min(c,d));
                float high = Mathf.Max(Mathf.Max(a,b),Mathf.Max(c,d));
                int start = Mathf.Max(1,Mathf.FloorToInt((low-map.water)/interval)+1);
                int end = Mathf.FloorToInt((high-map.water)/interval);
                for (int k = start; k <= end; k++)
                {
                    float v = map.water + k * interval;
                    Node bottom = (a >= v) != (b >= v) ? Crossing(x,y,false,k) : null;
                    Node right = (b >= v) != (c >= v) ? Crossing(x+1,y,true,k) : null;
                    Node top = (c >= v) != (d >= v) ? Crossing(x,y+1,false,k) : null;
                    Node left = (d >= v) != (a >= v) ? Crossing(x,y,true,k) : null;
                    if (bottom != null && right != null && top != null && left != null)
                    {
                        if ((a-v)*(c-v) >= (b-v)*(d-v))
                        {
                            Connect(bottom,right);
                            Connect(top,left);
                        }
                        else
                        {
                            Connect(bottom,left);
                            Connect(right,top);
                        }
                    }
                    else
                    {
                        Node from = bottom ?? right ?? top;
                        Node to = left ?? top ?? right;
                        if (from != null && to != null && from != to) Connect(from,to);
                    }
                }
            }

            void Trace(Node start)
            {
                if (start.visited || start.first == null) return;
                List<Vector2> points = new();
                float length = 0, score = 0;
                Node current = start, prev = null;
                while (current != null)
                {
                    if (prev != null) length += Vector2.Distance(prev.point,current.point) * map.step;
                    points.Add(current.point);
                    score += current.score;
                    if (current.visited) break;
                    current.visited = true;
                    Node next = current.first == prev ? current.second : current.first;
                    prev = current;
                    current = next;
                }
                if (length >= minLength) paths.Add((points,score / points.Count));
            }
            foreach (Node node in nodes.Values) if (node.second == null) Trace(node);
            foreach (Node node in nodes.Values) Trace(node);

            paths.Sort((a,b) => b.rank.CompareTo(a.rank));
            var selected = new List<List<Vector2>>();
            var occupied = new HashSet<Vector2Int>();
            float cell = Mathf.Max(1, separation / map.step);
            foreach (var (points,_) in paths)
            {
                bool overlaps = false;
                if (separation > 0)
                {
                    foreach (Vector2 p in points)
                    {
                        Vector2Int bucket = Vector2Int.FloorToInt(p / cell);
                        if (occupied.Contains(bucket)) { overlaps = true; break; }
                    }
                }
                if (overlaps) continue;
                selected.Add(points);
                foreach (Vector2 p in points)
                {
                    Vector2Int bucket = Vector2Int.FloorToInt(p / cell);
                    for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++)
                        occupied.Add(bucket + new Vector2Int(i,j));
                }
            }
            return selected;
        }
    }
}
