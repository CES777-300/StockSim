using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>俯视 2D 城市里的一个坐标点（世界单位，1280x720 地图）。</summary>
    public struct DeliveryPoint
    {
        public float X;
        public float Y;

        public DeliveryPoint(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>外卖单状态：等取餐、送餐中、已送达、超时差评。</summary>
    public enum DeliveryOrderStatus
    {
        Waiting,
        Carrying,
        Done,
        Failed
    }

    public enum DeliveryMission { Classic, Detour, Relay }

    // A temporary work site occupies half of a horizontal street. The other side stays open.
    public readonly struct DeliveryWork
    {
        public readonly float X, StreetY;
        public readonly int Side;
        public const float HalfLength = 32f;
        public DeliveryWork(float x, float streetY, int side) { X = x; StreetY = streetY; Side = side; }
        public bool Slows(DeliveryPoint point)
        {
            float y = (point.Y - StreetY) * Side;
            return Math.Abs(point.X - X) < HalfLength + 4 && y > -4 && y < 36;
        }
    }

    /// <summary>一张外卖单。Waiting 在取餐点等骑手，Carrying 在送餐路上。</summary>
    public sealed class DeliveryOrder
    {
        public int Id;
        public string Restaurant;
        public string Dish;
        public string Customer;
        public string Address;
        public DeliveryPoint Pickup;
        public DeliveryPoint Drop;
        public float Limit;
        public float Elapsed;
        public DeliveryOrderStatus Status;
        public long FeeUnits;
        public bool Stamped { get; internal set; }
        public bool CrossedWork { get; internal set; }

        /// <summary>剩余时间（秒），不会小于 0。</summary>
        public float Remaining
        {
            get
            {
                float left = Limit - Elapsed;
                return left > 0f ? left : 0f;
            }
        }

        /// <summary>限时进度 0..1，UI 画倒计时条用。</summary>
        public float Progress
        {
            get
            {
                if (Limit <= 0f)
                    return 1f;
                float progress = Elapsed / Limit;
                if (progress < 0f)
                    return 0f;
                if (progress > 1f)
                    return 1f;
                return progress;
            }
        }

        /// <summary>地图标记 X：等取餐时在取餐点，送餐中在送达点。</summary>
        public float MarkerX
        {
            get { return Status == DeliveryOrderStatus.Carrying ? Drop.X : Pickup.X; }
        }

        public float MarkerY
        {
            get { return Status == DeliveryOrderStatus.Carrying ? Drop.Y : Pickup.Y; }
        }
    }

    /// <summary>不可穿过的建筑块。Kind 0/1/2 给渲染层做配色。</summary>
    public sealed class DeliveryBlock
    {
        public float X;
        public float Y;
        public float W;
        public float H;
        public int Kind;
    }

    /// <summary>一段柏油路（横或竖的整条路带）。</summary>
    public sealed class DeliveryRoad
    {
        public float X;
        public float Y;
        public float W;
        public float H;
    }

    /// <summary>路面上的确定性行驶车辆。Angle 单位是度，0 度朝 +X，逆时针为正。</summary>
    public sealed class DeliveryCar
    {
        public DeliveryPoint Position;
        public float Angle;
        public float Speed;
    }

    /// <summary>骑手。Position 公开可写，测试/调试可以直接传送。</summary>
    public sealed class DeliveryRider
    {
        public DeliveryPoint Position;
        public float Heading;
        public float Speed;
        public float Stamina;
        public float Stun;
        public float Boost;
    }

    /// <summary>班次结算。</summary>
    public sealed class DeliveryResult
    {
        public int Delivered;
        public int FailedOrders;
        public int BestCombo;
        public long IncomeUnits;
        public int Score;
        public int ChallengePoints;
        public string Grade;
        public string Summary;
    }

    /// <summary>一帧输入。X/Y 是方向向量（不必归一化），Interact 在按下的沿触发一次。</summary>
    public struct DeliveryInput
    {
        public float X;
        public float Y;
        public bool Boost;
        public bool Interact;
        public bool Brake;
    }

    /// <summary>
    /// 炒股模拟器里的小游戏：外卖骑手。固定 60Hz 推进，纯 C# 无 UnityEngine。
    /// 同一 seed + 同一输入序列逐 tick 一致；金额用 1/10000 元为单位（Money 单位）。
    /// </summary>
    public sealed class DeliveryGame
    {
        // ===== 世界与节奏 =====
        const float MapWidth = 1280f;
        const float MapHeight = 720f;
        const float ShiftSeconds = 120f;
        const float TickSeconds = 1f / 60f;
        const double TickSecondsDouble = 1.0 / 60.0;
        const int ShiftTicks = 7200;

        const float RoadHalfWidth = 32f;
        const float BlockMargin = 18f;
        const float WorldMargin = 4f;

        // ===== 骑手 =====
        const float RiderRadius = 9f;
        const float InteractRadius = 34f;
        const float BaseSpeed = 220f;
        const float BoostSpeed = 340f;
        const float Acceleration = 900f;
        const float Braking = 1500f;
        const float TurnRate = 16f;
        const float StaminaDrainPerSecond = 0.30f;
        const float StaminaRegenPerSecond = 0.20f;
        const float StaminaUnlock = 0.25f;
        const float BoostRisePerSecond = 8f;
        const float BoostFallPerSecond = 5f;
        const float BlockContactSlack = 0.5f;
        const float ImpactStunMin = 0.4f;
        const float ImpactStunMax = 0.8f;
        const float PunctualSeconds = 5f;

        // ===== 车 =====
        const float CarHalfLength = 24f;
        const float CarHalfWidth = 12f;
        const float CarLaneOffset = 12f;
        const float CarWrapMargin = 80f;
        const float DegreesToRadians = 0.01745329252f;

        // ===== 订单 =====
        const int MaxActiveOrders = 2;
        const int OrderMinLimit = 45;
        const int OrderMaxLimit = 60;
        const long FeeMinFen = 600L;
        const long FeeMaxFen = 1400L;

        static readonly string[] RestaurantNames =
        {
            "老张牛肉面", "川味小馆", "幸福饺子馆", "阿婆煲仔饭", "晨光豆浆铺",
            "码头烤鱼", "甜心奶茶", "福记粥铺", "小满寿司", "胖哥炸鸡"
        };

        static readonly string[] Dishes =
        {
            "红烧牛肉面", "宫保鸡丁", "三鲜水饺", "腊味煲仔饭", "油条豆浆",
            "豆豉烤鱼", "桂花乌龙", "皮蛋瘦肉粥", "三文鱼寿司", "香辣炸鸡"
        };

        static readonly string[] Surnames =
        {
            "李", "王", "张", "刘", "陈", "杨", "赵", "黄", "周", "吴",
            "徐", "孙", "马", "朱", "胡", "郭"
        };

        static readonly string[] GivenNames =
        {
            "伟", "芳", "娜", "敏", "静", "磊", "洋", "勇", "艳", "杰",
            "涛", "明", "超", "秀英", "晓东", "雨欣", "子涵", "嘉怡"
        };

        static readonly string[] Streets =
        {
            "梧桐路", "朝阳路", "和平街", "光明路", "南环路", "滨江道", "玉兰巷", "新华街"
        };

        readonly List<DeliveryBlock> _blocks = new List<DeliveryBlock>();
        readonly List<DeliveryRoad> _roads = new List<DeliveryRoad>();
        readonly List<DeliveryCar> _cars = new List<DeliveryCar>();
        readonly List<DeliveryOrder> _active = new List<DeliveryOrder>();
        readonly DeliveryRider _rider = new DeliveryRider();

        float[] _verticalRoads = new float[0];
        float[] _horizontalRoads = new float[0];

        PcgRandom _orderRandom;
        DeliveryResult _result;
        string _toast = "";
        int _ticks;
        int _nextOrderId;
        int _delivered;
        int _failedCount;
        int _combo;
        int _bestCombo;
        int _onTimeDelivered;
        long _incomeUnits;
        bool _finished;
        bool _boostLocked;
        bool _interactHeld;
        bool _interactQueued;
        bool _wasTouchingBlock;
        double _accumulator;

        public DeliveryMission Mission { get; }
        public int CleanStreak { get; private set; }
        public int BestClean { get; private set; }
        public int Crossings { get; private set; }
        public int DetourDeliveries { get; private set; }
        public int RelayDeliveries { get; private set; }
        public int Progress => Mission == DeliveryMission.Relay ? RelayDeliveries :
            Mission == DeliveryMission.Detour ? DetourDeliveries : BestClean;
        public int Goal => Mission == DeliveryMission.Detour ? 4 : 3;
        public int ChallengeBonus => Progress >= Goal ? (Mission == DeliveryMission.Classic ? 3 : 8) : 0;
        public DeliveryPoint Station { get; private set; }
        public bool InWorkZone { get; private set; }
        public IReadOnlyList<DeliveryWork> Works => _works;
        public int WorkSeconds => 20 - (_ticks / 60) % 20;
        readonly List<DeliveryWork> _works = new List<DeliveryWork>();
        PcgRandom _streetRandom;

        public DeliveryGame(ulong seed, DeliveryMission mission = DeliveryMission.Classic)
        {
            Mission = mission;
            BuildCity(seed);
            _streetRandom = new PcgRandom(seed ^ 0xCB16267A0B28D51FUL);
            if (mission == DeliveryMission.Detour) MoveWorks();
            BuildCars(seed);
            _orderRandom = new PcgRandom(seed ^ 0x6A09E667F3BCC909UL);

            float spawnX = _verticalRoads[_verticalRoads.Length / 2];
            float spawnY = _horizontalRoads[_horizontalRoads.Length / 2];
            _rider.Position = new DeliveryPoint(spawnX, spawnY);
            _rider.Heading = 0f;
            _rider.Speed = 0f;
            _rider.Stamina = 1f;
            _rider.Stun = 0f;
            _rider.Boost = 0f;
            if (mission == DeliveryMission.Relay) MoveStation();

            for (int i = 0; i < MaxActiveOrders; i++)
                _active.Add(SpawnOrder());

            _toast = "班次开始：去餐厅取餐";
        }

        // ===== 只读视图 =====

        public float WorldWidth
        {
            get { return MapWidth; }
        }

        public float WorldHeight
        {
            get { return MapHeight; }
        }

        public float ShiftLength
        {
            get { return ShiftSeconds; }
        }

        public float ShiftLeft
        {
            get
            {
                float left = ShiftSeconds - (float)(_ticks * TickSecondsDouble);
                return left > 0f ? left : 0f;
            }
        }

        public bool Finished
        {
            get { return _finished; }
        }

        /// <summary>班次结束前为 null。</summary>
        public DeliveryResult Result
        {
            get { return _result; }
        }

        public DeliveryRider Rider
        {
            get { return _rider; }
        }

        public IReadOnlyList<DeliveryBlock> Blocks
        {
            get { return _blocks; }
        }

        public IReadOnlyList<DeliveryRoad> Roads
        {
            get { return _roads; }
        }

        public IReadOnlyList<DeliveryCar> Cars
        {
            get { return _cars; }
        }

        /// <summary>进行中的订单（Waiting / Carrying），完成或失败后立刻补新单。</summary>
        public IReadOnlyList<DeliveryOrder> Orders
        {
            get { return _active; }
        }

        /// <summary>当前主单：剩余时间最短的活动单。</summary>
        public DeliveryOrder Target
        {
            get
            {
                DeliveryOrder best = null;
                for (int i = 0; i < _active.Count; i++)
                {
                    DeliveryOrder order = _active[i];
                    if (best == null || order.Remaining < best.Remaining)
                        best = order;
                }
                return best;
            }
        }

        public int Delivered
        {
            get { return _delivered; }
        }

        public int FailedCount
        {
            get { return _failedCount; }
        }

        public int Combo
        {
            get { return _combo; }
        }

        public long IncomeUnits
        {
            get { return _incomeUnits; }
        }

        /// <summary>最近一条事件的中文提示。</summary>
        public string Toast
        {
            get { return _toast; }
        }

        // ===== 推进 =====

        /// <summary>
        /// 推进 deltaSeconds。内部固定 1/60 秒一个 tick，与帧率无关。
        /// Interact 在按下的沿触发一次；同一次按住不会被重复消费。
        /// </summary>
        public void Step(float deltaSeconds, DeliveryInput input)
        {
            if (input.Interact && !_interactHeld)
                _interactQueued = true;
            _interactHeld = input.Interact;

            if (_finished || deltaSeconds <= 0f)
                return;

            double add = deltaSeconds;
            if (add > 0.5)
                add = 0.5;
            _accumulator += add;
            while (_accumulator >= TickSeconds)
            {
                Tick(input);
                _accumulator -= TickSeconds;
                if (_finished)
                {
                    _accumulator = 0.0;
                    break;
                }
            }
        }

        /// <summary>以固定 1/60 步长连续 Step 若干秒。</summary>
        public void Advance(float seconds, DeliveryInput input)
        {
            if (seconds <= 0f)
                return;
            float remaining = seconds;
            while (remaining > 0f && !_finished)
            {
                float chunk = remaining > 0.25f ? 0.25f : remaining;
                Step(chunk, input);
                remaining -= chunk;
            }
        }

        void Tick(DeliveryInput input)
        {
            if (_interactQueued)
            {
                _interactQueued = false;
                TryInteract();
            }

            int hits = Collisions, expired = _failedCount;
            if (Mission == DeliveryMission.Detour)
            {
                if (_ticks > 0 && _ticks % (60 * 20) == 0) MoveWorks();
                CheckWorkZone();
            }
            UpdateCars();
            UpdateRider(input);

            bool touchingBlock = ResolveRiderBlocks();
            if (touchingBlock && !_wasTouchingBlock && _rider.Stun <= 0f && _rider.Speed > 40f)
            {
                _rider.Stun = ImpactStunMin + (ImpactStunMax - ImpactStunMin) * Clamp01((_rider.Speed - 40f) / 300f);
                _rider.Speed = 0f;
                Collisions++;
                _toast = "碰到建筑，减速 " + _rider.Stun.ToString("0.0") + " 秒";
            }
            _wasTouchingBlock = touchingBlock;

            ResolveRiderCars();
            if (Mission == DeliveryMission.Relay) CheckStation();
            UpdateOrders();
            if (hits != Collisions || expired != _failedCount) CleanStreak = 0;

            _ticks++;
            if (_ticks >= ShiftTicks)
                Finish();
        }

        void MoveWorks()
        {
            _works.Clear();
            foreach (float y in _horizontalRoads)
            {
                int left = _streetRandom.Range(0, _verticalRoads.Length - 1);
                float x = (_verticalRoads[left] + _verticalRoads[left+1]) * 0.5f;
                _works.Add(new DeliveryWork(x, y, _streetRandom.Range(0,2) == 0 ? -1 : 1));
            }
        }

        void CheckWorkZone()
        {
            bool inside = false;
            foreach (var zone in _works)
                if (zone.Slows(_rider.Position)) { inside = true; break; }
            if (inside)
            {
                foreach (var order in _active)
                    if (order.Status == DeliveryOrderStatus.Carrying) order.CrossedWork = true;
                if (!InWorkZone)
                {
                    Crossings++;
                    _toast = "驶入施工区    /    车辆减速，沿箭头绕行";
                }
            }
            InWorkZone = inside;
        }

        void MoveStation()
        {
            int col = _streetRandom.Range(0,_verticalRoads.Length);
            int row = _streetRandom.Range(0,_horizontalRoads.Length);
            if (Math.Abs(_verticalRoads[col] - _rider.Position.X) < 80f)
                col = (col + 1) % _verticalRoads.Length;
            Station = new DeliveryPoint(_verticalRoads[col], _horizontalRoads[row]);
        }

        void CheckStation()
        {
            if (DistanceSquared(_rider.Position,Station) > 32*32) return;
            bool found = false;
            foreach (var order in _active)
            {
                if (order.Status != DeliveryOrderStatus.Carrying || order.Stamped) continue;
                order.Stamped = true;
                found = true;
            }
            if (!found) return;
            _rider.Stamina = 1;
            _boostLocked = false;
            _protectedThrough = _ticks + 90;
            _toast = "驿站盖章    /    体力已补满，送达后计入接力";
            MoveStation();
        }

        // ===== 城市 =====

        void BuildCity(ulong seed)
        {
            var random = new PcgRandom(seed ^ 0x8F3D9A72C1B54E67UL);

            int verticalCount = 3 + random.Range(0, 2);
            int horizontalCount = 2 + random.Range(0, 2);
            _verticalRoads = new float[verticalCount];
            _horizontalRoads = new float[horizontalCount];
            for (int i = 0; i < verticalCount; i++)
                _verticalRoads[i] = (i + 1) * MapWidth / (verticalCount + 1);
            for (int i = 0; i < horizontalCount; i++)
                _horizontalRoads[i] = (i + 1) * MapHeight / (horizontalCount + 1);

            for (int i = 0; i < verticalCount; i++)
            {
                _roads.Add(new DeliveryRoad
                {
                    X = _verticalRoads[i] - RoadHalfWidth,
                    Y = 0f,
                    W = RoadHalfWidth * 2f,
                    H = MapHeight
                });
            }
            for (int i = 0; i < horizontalCount; i++)
            {
                _roads.Add(new DeliveryRoad
                {
                    X = 0f,
                    Y = _horizontalRoads[i] - RoadHalfWidth,
                    W = MapWidth,
                    H = RoadHalfWidth * 2f
                });
            }

            // 路口之间的街区放建筑块，四周留人行道。
            for (int column = 0; column <= verticalCount; column++)
            {
                float left = column == 0 ? 0f : _verticalRoads[column - 1] + RoadHalfWidth;
                float right = column == verticalCount ? MapWidth : _verticalRoads[column] - RoadHalfWidth;
                for (int row = 0; row <= horizontalCount; row++)
                {
                    float bottom = row == 0 ? 0f : _horizontalRoads[row - 1] + RoadHalfWidth;
                    float top = row == horizontalCount ? MapHeight : _horizontalRoads[row] - RoadHalfWidth;
                    float x = left + BlockMargin;
                    float y = bottom + BlockMargin;
                    float width = right - left - BlockMargin * 2f;
                    float height = top - bottom - BlockMargin * 2f;
                    if (width < 40f || height < 40f)
                        continue;
                    _blocks.Add(new DeliveryBlock
                    {
                        X = x,
                        Y = y,
                        W = width,
                        H = height,
                        Kind = random.Range(0, 3)
                    });
                }
            }
        }

        void BuildCars(ulong seed)
        {
            var random = new PcgRandom(seed ^ 0xBB67AE8584CAA73BUL);
            for (int i = 0; i < _verticalRoads.Length; i++)
            {
                float center = _verticalRoads[i];
                for (int d = 0; d < 2; d++)
                {
                    int direction = d == 0 ? 1 : -1;
                    int count = 1 + random.Range(0, 2);
                    for (int k = 0; k < count; k++)
                    {
                        float speed = 110f + random.Range(0, 61);
                        float along = 40f + random.Range(0, (int)MapHeight - 80);
                        float lane = center + direction * CarLaneOffset;
                        _cars.Add(new DeliveryCar
                        {
                            Position = new DeliveryPoint(lane, along),
                            Angle = direction > 0 ? 90f : -90f,
                            Speed = speed
                        });
                    }
                }
            }
            for (int i = 0; i < _horizontalRoads.Length; i++)
            {
                float center = _horizontalRoads[i];
                for (int d = 0; d < 2; d++)
                {
                    int direction = d == 0 ? 1 : -1;
                    int count = 1 + random.Range(0, 2);
                    for (int k = 0; k < count; k++)
                    {
                        float speed = 110f + random.Range(0, 61);
                        float along = 40f + random.Range(0, (int)MapWidth - 80);
                        float lane = center - direction * CarLaneOffset;
                        _cars.Add(new DeliveryCar
                        {
                            Position = new DeliveryPoint(along, lane),
                            Angle = direction > 0 ? 0f : 180f,
                            Speed = speed
                        });
                    }
                }
            }
        }

        // ===== 订单 =====

        DeliveryOrder SpawnOrder()
        {
            DeliveryPoint pickup = NextSpot(ref _orderRandom);
            DeliveryPoint drop = NextSpot(ref _orderRandom);
            int guard = 12;
            while (guard-- > 0 && DistanceSquared(pickup, drop) < 180f * 180f)
                drop = NextSpot(ref _orderRandom);

            int restaurantIndex = _orderRandom.Range(0, RestaurantNames.Length);
            float distance = (float)Math.Sqrt(DistanceSquared(pickup, drop));
            long feeFen = FeeMinFen + (long)Math.Min((float)(FeeMaxFen - FeeMinFen), distance * 0.65f);
            if (feeFen < FeeMinFen)
                feeFen = FeeMinFen;
            if (feeFen > FeeMaxFen)
                feeFen = FeeMaxFen;

            return new DeliveryOrder
            {
                Id = ++_nextOrderId,
                Restaurant = RestaurantNames[restaurantIndex],
                Dish = Dishes[restaurantIndex],
                Customer = Surnames[_orderRandom.Range(0, Surnames.Length)] + GivenNames[_orderRandom.Range(0, GivenNames.Length)],
                Address = Streets[_orderRandom.Range(0, Streets.Length)] + " " + (1 + _orderRandom.Range(0, 200)) + " 号",
                Pickup = pickup,
                Drop = drop,
                Limit = OrderMinLimit + _orderRandom.Range(0, OrderMaxLimit - OrderMinLimit + 1),
                Elapsed = 0f,
                Status = DeliveryOrderStatus.Waiting,
                FeeUnits = feeFen * Money.UnitsPerFen
            };
        }

        /// <summary>取餐/送达点都落在路面上（路口或路中间），保证骑手够得到。</summary>
        DeliveryPoint NextSpot(ref PcgRandom random)
        {
            if (random.Range(0, 100) < 40)
            {
                int column = random.Range(0, _verticalRoads.Length);
                int row = random.Range(0, _horizontalRoads.Length);
                return new DeliveryPoint(
                    _verticalRoads[column] + random.Range(-8, 9),
                    _horizontalRoads[row] + random.Range(-8, 9));
            }
            if (random.Range(0, 2) == 0)
            {
                int roadRow = random.Range(0, _horizontalRoads.Length);
                return new DeliveryPoint(
                    random.Range(60, (int)MapWidth - 60),
                    _horizontalRoads[roadRow] + random.Range(-16, 17));
            }
            int roadColumn = random.Range(0, _verticalRoads.Length);
            return new DeliveryPoint(
                _verticalRoads[roadColumn] + random.Range(-16, 17),
                random.Range(60, (int)MapHeight - 60));
        }

        void UpdateOrders()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                DeliveryOrder order = _active[i];
                order.Elapsed += TickSeconds;
                if (order.Elapsed >= order.Limit)
                {
                    order.Status = DeliveryOrderStatus.Failed;
                    _active.RemoveAt(i);
                    _failedCount++;
                    _combo = 0;
                    _toast = "超时 差评 · " + order.Customer;
                }
            }
            while (_active.Count < MaxActiveOrders)
                _active.Add(SpawnOrder());
        }

        // ===== 交互 =====

        void TryInteract()
        {
            float bestDistance = InteractRadius * InteractRadius;
            DeliveryOrder best = null;

            // 先送到手的单，再取新餐。
            for (int i = 0; i < _active.Count; i++)
            {
                DeliveryOrder order = _active[i];
                if (order.Status != DeliveryOrderStatus.Carrying)
                    continue;
                float distance = DistanceSquared(_rider.Position, order.Drop);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = order;
                }
            }
            if (best != null)
            {
                Complete(best);
                return;
            }

            for (int i = 0; i < _active.Count; i++)
            {
                DeliveryOrder order = _active[i];
                if (order.Status != DeliveryOrderStatus.Waiting)
                    continue;
                float distance = DistanceSquared(_rider.Position, order.Pickup);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = order;
                }
            }
            if (best != null)
                Take(best);
        }

        void Take(DeliveryOrder order)
        {
            order.Status = DeliveryOrderStatus.Carrying;
            _toast = "已取餐 · " + order.Restaurant + " " + order.Dish;
        }

        void Complete(DeliveryOrder order)
        {
            float remaining = order.Remaining;
            order.Status = DeliveryOrderStatus.Done;
            _active.Remove(order);

            _delivered++;
            BestClean = Math.Max(BestClean, ++CleanStreak);
            if (Mission == DeliveryMission.Relay && order.Stamped) RelayDeliveries++;
            if (Mission == DeliveryMission.Detour && !order.CrossedWork) DetourDeliveries++;
            _combo++;
            if (_combo > _bestCombo)
                _bestCombo = _combo;

            bool onTime = remaining >= PunctualSeconds;
            if (onTime)
                _onTimeDelivered++;

            long tip = onTime ? order.FeeUnits * 2 / 10 : 0;
            long comboBonus = _combo * 20L * Money.UnitsPerFen;
            long comboCap = 200L * Money.UnitsPerFen;
            if (comboBonus > comboCap)
                comboBonus = comboCap;
            long total = order.FeeUnits + tip + comboBonus;
            _incomeUnits += total;
            _toast = (onTime ? "送达 +" : "压哨送达 +") + new Money(total).ToYuanString() + " 元";
        }

        // ===== 骑手 =====

        void UpdateRider(DeliveryInput input)
        {
            DeliveryRider rider = _rider;
            float dt = TickSeconds;

            if (rider.Stun > 0f)
            {
                rider.Stun -= dt;
                if (rider.Stun < 0f)
                    rider.Stun = 0f;
                rider.Speed = MoveToward(rider.Speed, 0f, Braking * dt);
                rider.Boost = MoveToward(rider.Boost, 0f, BoostFallPerSecond * dt);
                ClampWorld();
                return;
            }

            float x = input.X;
            float y = input.Y;
            float length = (float)Math.Sqrt(x * x + y * y);
            bool hasInput = length > 0.01f;
            if (hasInput)
            {
                x /= length;
                y /= length;
            }

            bool boosting = input.Boost && !input.Brake && hasInput && !_boostLocked && !InWorkZone;
            if (boosting)
            {
                rider.Stamina -= StaminaDrainPerSecond * dt;
                if (rider.Stamina <= 0f)
                {
                    rider.Stamina = 0f;
                    _boostLocked = true;
                    boosting = false;
                }
            }
            else
            {
                rider.Stamina += StaminaRegenPerSecond * dt;
                if (rider.Stamina > 1f)
                    rider.Stamina = 1f;
                if (rider.Stamina >= StaminaUnlock)
                    _boostLocked = false;
            }

            float boostTarget = boosting ? 1f : 0f;
            rider.Boost = MoveToward(rider.Boost, boostTarget, (boosting ? BoostRisePerSecond : BoostFallPerSecond) * dt);

            float targetSpeed = hasInput ? (boosting ? BoostSpeed : BaseSpeed) : 0f;
            if (InWorkZone)
            {
                targetSpeed = Math.Min(targetSpeed, 78);
                rider.Speed = Math.Min(rider.Speed, 78);
            }
            if (input.Brake) targetSpeed = 0;
            float rate = input.Brake ? Braking * 3f : targetSpeed > rider.Speed ? Acceleration : Braking;
            rider.Speed = MoveToward(rider.Speed, targetSpeed, rate * dt);

            if (hasInput)
            {
                float desired = (float)Math.Atan2(y, x);
                rider.Heading = TurnToward(rider.Heading, desired, TurnRate * dt);
            }

            if (rider.Speed > 0.01f)
            {
                float step = rider.Speed * dt;
                float cos = (float)Math.Cos(rider.Heading);
                float sin = (float)Math.Sin(rider.Heading);
                rider.Position = new DeliveryPoint(
                    rider.Position.X + cos * step,
                    rider.Position.Y + sin * step);
            }

            ClampWorld();
        }

        void ClampWorld()
        {
            float x = _rider.Position.X;
            float y = _rider.Position.Y;
            if (x < WorldMargin)
                x = WorldMargin;
            else if (x > MapWidth - WorldMargin)
                x = MapWidth - WorldMargin;
            if (y < WorldMargin)
                y = WorldMargin;
            else if (y > MapHeight - WorldMargin)
                y = MapHeight - WorldMargin;
            _rider.Position = new DeliveryPoint(x, y);
        }

        /// <summary>把骑手推出所有建筑，返回这一刻是否贴着墙（用于撞墙硬直，避免贴着墙每 tick 重复硬直）。</summary>
        bool ResolveRiderBlocks()
        {
            float touchDistance = RiderRadius + BlockContactSlack;
            float touchSquared = touchDistance * touchDistance;
            bool touching = false;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < _blocks.Count; i++)
                {
                    DeliveryBlock block = _blocks[i];
                    float nearestX = Clamp(_rider.Position.X, block.X, block.X + block.W);
                    float nearestY = Clamp(_rider.Position.Y, block.Y, block.Y + block.H);
                    float dx = _rider.Position.X - nearestX;
                    float dy = _rider.Position.Y - nearestY;
                    float squared = dx * dx + dy * dy;
                    if (squared <= touchSquared)
                        touching = true;
                    if (squared >= RiderRadius * RiderRadius)
                        continue;
                    PushOutOf(block.X, block.Y, block.X + block.W, block.Y + block.H, dx, dy);
                    touching = true;
                }
            }
            ClampWorld();
            return touching;
        }

        int _protectedThrough = 90;
        public bool Protected => _ticks < _protectedThrough;
        public int Collisions { get; private set; }

        void ResolveRiderCars()
        {
            if (_rider.Stun > 0f || Protected)
                return;
            for (int i = 0; i < _cars.Count; i++)
            {
                DeliveryCar car = _cars[i];
                float angle = car.Angle * DegreesToRadians;
                bool vertical = Math.Abs(Math.Cos(angle)) < 0.5;
                float halfW = vertical ? CarHalfWidth : CarHalfLength;
                float halfH = vertical ? CarHalfLength : CarHalfWidth;
                float left = car.Position.X - halfW;
                float right = car.Position.X + halfW;
                float bottom = car.Position.Y - halfH;
                float top = car.Position.Y + halfH;
                float nearestX = Clamp(_rider.Position.X, left, right);
                float nearestY = Clamp(_rider.Position.Y, bottom, top);
                float dx = _rider.Position.X - nearestX;
                float dy = _rider.Position.Y - nearestY;
                if (dx * dx + dy * dy >= RiderRadius * RiderRadius)
                    continue;

                PushOutOf(left, bottom, right, top, dx, dy);
                _rider.Stun = ImpactStunMin + (ImpactStunMax - ImpactStunMin) * Clamp01((car.Speed - 110f) / 190f);
                _rider.Speed = 0f;
                _protectedThrough = _ticks + 90;
                Collisions++;
                _toast = "碰到车辆，减速 " + _rider.Stun.ToString("0.0") + " 秒";
                break;
            }
        }

        void PushOutOf(float left, float bottom, float right, float top, float dx, float dy)
        {
            DeliveryPoint position = _rider.Position;
            if (dx * dx + dy * dy > 0.0001f)
            {
                float distance = (float)Math.Sqrt(dx * dx + dy * dy);
                float push = RiderRadius - distance;
                if (push > 0f)
                {
                    _rider.Position = new DeliveryPoint(
                        position.X + dx / distance * push,
                        position.Y + dy / distance * push);
                }
                return;
            }

            // 中心落在矩形内部：沿最近的一条边推出去。
            float toLeft = position.X - left;
            float toRight = right - position.X;
            float toBottom = position.Y - bottom;
            float toTop = top - position.Y;
            float best = toLeft;
            int side = 0;
            if (toRight < best)
            {
                best = toRight;
                side = 1;
            }
            if (toBottom < best)
            {
                best = toBottom;
                side = 2;
            }
            if (toTop < best)
            {
                best = toTop;
                side = 3;
            }
            switch (side)
            {
                case 0:
                    _rider.Position = new DeliveryPoint(left - RiderRadius, position.Y);
                    break;
                case 1:
                    _rider.Position = new DeliveryPoint(right + RiderRadius, position.Y);
                    break;
                case 2:
                    _rider.Position = new DeliveryPoint(position.X, bottom - RiderRadius);
                    break;
                default:
                    _rider.Position = new DeliveryPoint(position.X, top + RiderRadius);
                    break;
            }
        }

        // ===== 车 =====

        void UpdateCars()
        {
            float dt = TickSeconds;
            for (int i = 0; i < _cars.Count; i++)
            {
                DeliveryCar car = _cars[i];
                float angle = car.Angle * DegreesToRadians;
                float cos = (float)Math.Cos(angle);
                float sin = (float)Math.Sin(angle);
                float x = car.Position.X + cos * car.Speed * dt;
                float y = car.Position.Y + sin * car.Speed * dt;
                if (Math.Abs(cos) < 0.5f)
                {
                    // 竖路：沿 Y 循环。
                    if (y > MapHeight + CarWrapMargin)
                        y = -CarWrapMargin;
                    else if (y < -CarWrapMargin)
                        y = MapHeight + CarWrapMargin;
                }
                else
                {
                    // 横路：沿 X 循环。
                    if (x > MapWidth + CarWrapMargin)
                        x = -CarWrapMargin;
                    else if (x < -CarWrapMargin)
                        x = MapWidth + CarWrapMargin;
                }
                car.Position = new DeliveryPoint(x, y);
            }
        }

        // ===== 结算 =====

        void Finish()
        {
            if (_finished)
                return;
            _finished = true;
            _rider.Speed = 0f;
            _rider.Boost = 0f;
            _rider.Stun = 0f;

            int baseScore = ComputeScore();
            int score = Math.Min(100, baseScore + ChallengeBonus);
            string grade = GradeFor(score);
            _result = new DeliveryResult
            {
                Delivered = _delivered,
                FailedOrders = _failedCount,
                BestCombo = _bestCombo,
                IncomeUnits = _incomeUnits,
                Score = score,
                ChallengePoints = score - baseScore,
                Grade = grade,
                Summary = BuildSummary()
            };
            _toast = "班次结束 · 评级 " + grade;
        }

        int ComputeScore()
        {
            int deliveryPoints = _delivered * 4;
            if (deliveryPoints > 32)
                deliveryPoints = 32;
            int punctualityPoints = _delivered > 0 ? 15 * _onTimeDelivered / _delivered : 0;
            int comboPoints = _bestCombo * 2;
            if (comboPoints > 10)
                comboPoints = 10;
            int failurePenalty = _failedCount * 5;
            if (failurePenalty > 25)
                failurePenalty = 25;
            int score = 40 + deliveryPoints + punctualityPoints + comboPoints - failurePenalty;
            if (score < 0)
                score = 0;
            if (score > 100)
                score = 100;
            return score;
        }

        static string GradeFor(int score)
        {
            if (score >= 90)
                return "S";
            if (score >= 80)
                return "A";
            if (score >= 65)
                return "B";
            if (score >= 50)
                return "C";
            return "D";
        }

        string BuildSummary()
        {
            int punctualPercent = _delivered > 0 ? 100 * _onTimeDelivered / _delivered : 0;
            return "班次结束：送达 " + _delivered + " 单，超时 " + _failedCount + " 单，收入 "
                + new Money(_incomeUnits).ToYuanString() + " 元，最高连击 " + _bestCombo
                + "，准时率 " + punctualPercent + "%。";
        }

        // ===== 小工具 =====

        static float DistanceSquared(DeliveryPoint a, DeliveryPoint b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return dx * dx + dy * dy;
        }

        static float Clamp(float value, float min, float max)
        {
            if (value < min)
                return min;
            if (value > max)
                return max;
            return value;
        }

        static float Clamp01(float value)
        {
            if (value < 0f)
                return 0f;
            if (value > 1f)
                return 1f;
            return value;
        }

        static float MoveToward(float current, float target, float maxDelta)
        {
            if (current < target)
            {
                current += maxDelta;
                if (current > target)
                    current = target;
            }
            else if (current > target)
            {
                current -= maxDelta;
                if (current < target)
                    current = target;
            }
            return current;
        }

        static float TurnToward(float current, float target, float maxStep)
        {
            const float Pi = 3.14159265f;
            const float TwoPi = 6.28318531f;
            float difference = target - current;
            while (difference > Pi)
                difference -= TwoPi;
            while (difference < -Pi)
                difference += TwoPi;
            if (difference > maxStep)
                difference = maxStep;
            else if (difference < -maxStep)
                difference = -maxStep;
            float heading = current + difference;
            while (heading > Pi)
                heading -= TwoPi;
            while (heading < -Pi)
                heading += TwoPi;
            return heading;
        }
    }
}
