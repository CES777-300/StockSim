using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    // Each road spans the map. Two parallel roads can be connected by any cross street.
    public sealed class DeliveryRoute
    {
        readonly List<DeliveryPoint> _nodes = new List<DeliveryPoint>(6);
        public IReadOnlyList<DeliveryPoint> Nodes => _nodes;
        public float Length { get; private set; }

        static bool Vertical(DeliveryRoad road) => road.H > road.W;
        static float Center(DeliveryRoad road) => Vertical(road) ? road.X + road.W / 2 : road.Y + road.H / 2;
        static DeliveryPoint Project(DeliveryPoint point, DeliveryRoad road) =>
            Vertical(road) ? new DeliveryPoint(Center(road), point.Y) : new DeliveryPoint(point.X, Center(road));
        static float Dist(DeliveryPoint from, DeliveryPoint to) => Math.Abs(from.X - to.X) + Math.Abs(from.Y - to.Y);

        static DeliveryRoad Closest(IReadOnlyList<DeliveryRoad> roads, DeliveryPoint point)
        {
            DeliveryRoad best = null;
            float distance = float.MaxValue;
            foreach (var road in roads)
            {
                float d = Dist(point, Project(point, road));
                if (d >= distance) continue;
                distance = d;
                best = road;
            }
            return best;
        }

        void Add(DeliveryPoint p)
        {
            if (_nodes.Count != 0)
            {
                float step = Dist(p, _nodes[_nodes.Count-1]);
                if (step < 0.01f) return;
                Length += step;
            }
            _nodes.Add(p);
        }

        public void Update(IReadOnlyList<DeliveryRoad> roads, DeliveryPoint from, DeliveryPoint to)
        {
            _nodes.Clear();
            Length = 0;
            if (roads == null || roads.Count == 0) return;
            var a = Closest(roads, from);
            var b = Closest(roads, to);
            var enter = Project(from, a);
            var exit = Project(to, b);
            Add(from);
            Add(enter);
            if (Vertical(a) != Vertical(b)) Add(Project(enter, b));
            else if (a != b)
            {
                float distance = float.MaxValue;
                DeliveryRoad cross = null;
                foreach (var road in roads)
                {
                    if (Vertical(a) == Vertical(road)) continue;
                    float d = Dist(enter, Project(enter, road)) + Dist(exit, Project(exit, road));
                    if (d >= distance) continue;
                    cross = road;
                    distance = d;
                }
                if (cross == null) { _nodes.Clear(); Length = 0; return; }
                Add(Project(enter, cross));
                Add(Project(exit, cross));
            }
            Add(exit);
            Add(to);
        }
    }
}
