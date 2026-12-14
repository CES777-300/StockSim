using NUnit.Framework;
using StockSim.Core;

namespace StockSim.Tests
{
    /// <summary>
    /// 外卖骑手小游戏的核心逻辑测试：确定性、碰撞、取送计分、超时、班次结算。
    /// </summary>
    public class DeliveryRunnerTests
    {
        const ulong Seed = 20260714UL;
        const float Dt = 1f / 60f;

        static DeliveryInput Idle
        {
            get { return new DeliveryInput(); }
        }

        [Test]
        public void SameSeed_SameInputs_ProduceSameRun()
        {
            var first = new DeliveryGame(Seed);
            var second = new DeliveryGame(Seed);

            Assert.Greater(first.Blocks.Count, 0);
            Assert.Greater(first.Roads.Count, 0);
            Assert.Greater(first.Cars.Count, 0);
            Assert.AreEqual(2, first.Orders.Count);
            Assert.IsNotNull(first.Target);
            Assert.AreEqual(first.WorldWidth, 1280f);
            Assert.AreEqual(first.WorldHeight, 720f);
            Assert.AreEqual(first.ShiftLength, 120f);

            for (int i = 0; i < 900; i++)
            {
                var input = new DeliveryInput
                {
                    X = (i / 150) % 2 == 0 ? 1f : -0.3f,
                    Y = (i / 110) % 2 == 0 ? 0.4f : -1f,
                    Boost = i % 200 < 70,
                    Interact = i % 137 == 0
                };
                first.Step(Dt, input);
                second.Step(Dt, input);
            }

            Assert.IsTrue(first.Rider.Position.X == second.Rider.Position.X);
            Assert.IsTrue(first.Rider.Position.Y == second.Rider.Position.Y);
            Assert.IsTrue(first.Rider.Heading == second.Rider.Heading);
            Assert.IsTrue(first.Rider.Speed == second.Rider.Speed);
            Assert.IsTrue(first.Rider.Stamina == second.Rider.Stamina);
            Assert.IsTrue(first.Rider.Stun == second.Rider.Stun);
            Assert.IsTrue(first.Rider.Boost == second.Rider.Boost);
            Assert.AreEqual(first.Delivered, second.Delivered);
            Assert.AreEqual(first.FailedCount, second.FailedCount);
            Assert.AreEqual(first.IncomeUnits, second.IncomeUnits);
            Assert.AreEqual(first.Combo, second.Combo);
            Assert.AreEqual(first.Toast, second.Toast);

            Assert.AreEqual(first.Orders.Count, second.Orders.Count);
            for (int i = 0; i < first.Orders.Count; i++)
            {
                DeliveryOrder a = first.Orders[i];
                DeliveryOrder b = second.Orders[i];
                Assert.AreEqual(a.Id, b.Id);
                Assert.AreEqual(a.Restaurant, b.Restaurant);
                Assert.AreEqual(a.Dish, b.Dish);
                Assert.AreEqual(a.Customer, b.Customer);
                Assert.AreEqual(a.Address, b.Address);
                Assert.AreEqual(a.Status, b.Status);
                Assert.AreEqual(a.Limit, b.Limit, 0.0001f);
                Assert.AreEqual(a.Elapsed, b.Elapsed, 0.0001f);
                Assert.AreEqual(a.FeeUnits, b.FeeUnits);
                Assert.IsTrue(a.Pickup.X == b.Pickup.X && a.Pickup.Y == b.Pickup.Y);
                Assert.IsTrue(a.Drop.X == b.Drop.X && a.Drop.Y == b.Drop.Y);
                Assert.AreEqual(a.MarkerX, b.MarkerX, 0.0001f);
                Assert.AreEqual(a.MarkerY, b.MarkerY, 0.0001f);
            }

            Assert.AreEqual(first.Cars.Count, second.Cars.Count);
            for (int i = 0; i < first.Cars.Count; i++)
            {
                DeliveryCar a = first.Cars[i];
                DeliveryCar b = second.Cars[i];
                Assert.IsTrue(a.Position.X == b.Position.X && a.Position.Y == b.Position.Y);
                Assert.AreEqual(a.Angle, b.Angle, 0.0001f);
                Assert.AreEqual(a.Speed, b.Speed, 0.0001f);
            }
        }

        [Test]
        public void Rider_CannotEnterBuildings()
        {
            var game = new DeliveryGame(Seed);

            // 找一栋左边是马路的建筑，从路边朝墙推进。
            DeliveryBlock wall = null;
            for (int i = 0; i < game.Blocks.Count; i++)
            {
                DeliveryBlock block = game.Blocks[i];
                if (block.X > 80f && block.Y > 80f)
                {
                    wall = block;
                    break;
                }
            }
            Assert.IsNotNull(wall, "城市里应该找得到中间的建筑块");

            game.Rider.Position = new DeliveryPoint(wall.X - 24f, wall.Y + wall.H * 0.5f);
            AssertOutsideBlocks(game);

            var towardWall = new DeliveryInput { X = 1f };
            for (int i = 0; i < 240; i++)
            {
                game.Step(Dt, towardWall);
                AssertOutsideBlocks(game);
            }

            Assert.Less(game.Rider.Position.X, wall.X, "骑手应停在墙外");
            Assert.GreaterOrEqual(wall.X - game.Rider.Position.X, 8f, "骑手应被墙挡住（至少留一个身位）");
        }

        [Test]
        public void PickupAndDeliver_EarnsIncomeAndScore()
        {
            var game = new DeliveryGame(Seed);
            DeliveryOrder order = game.Target;
            Assert.IsNotNull(order);
            Assert.AreEqual(DeliveryOrderStatus.Waiting, order.Status);

            // 传送到取餐点，按一次交互取餐。
            game.Rider.Position = order.Pickup;
            game.Step(Dt, new DeliveryInput { Interact = true });
            Assert.AreEqual(DeliveryOrderStatus.Carrying, order.Status);
            Assert.IsTrue(game.Toast.Contains("已取餐"));

            // 松开交互键，让下一次按下是新的沿。
            game.Step(Dt, Idle);
            int comboBefore = game.Combo;
            long incomeBefore = game.IncomeUnits;

            // 传送到送达点，交付。
            game.Rider.Position = order.Drop;
            game.Step(Dt, new DeliveryInput { Interact = true });

            Assert.AreEqual(DeliveryOrderStatus.Done, order.Status);
            Assert.AreEqual(1, game.Delivered);
            Assert.Greater(game.IncomeUnits, incomeBefore);
            Assert.Greater(game.Combo, comboBefore);
            Assert.IsTrue(game.Toast.Contains("送达"));

            // 跑到班次结束，Result 里 Score 必须为正。
            game.Advance(game.ShiftLength + 2f, Idle);
            Assert.IsTrue(game.Finished);
            Assert.IsNotNull(game.Result);
            Assert.Greater(game.Result.Score, 0);
            Assert.AreEqual(1, game.Result.Delivered);
            Assert.Greater(game.Result.IncomeUnits, 0L);
        }

        [Test]
        public void Order_TimesOut_CountsAsFailed()
        {
            var game = new DeliveryGame(Seed);
            DeliveryOrder order = game.Target;
            Assert.IsNotNull(order);

            game.Rider.Position = order.Pickup;
            game.Step(Dt, new DeliveryInput { Interact = true });
            Assert.AreEqual(DeliveryOrderStatus.Carrying, order.Status);

            int failedBefore = game.FailedCount;
            game.Advance(order.Limit + 2f, Idle);

            Assert.Greater(game.FailedCount, failedBefore);
            Assert.AreEqual(DeliveryOrderStatus.Failed, order.Status);
            Assert.AreEqual(0, game.Combo);
            Assert.IsFalse(game.Finished);
        }

        [Test]
        public void ShiftEnd_ProducesValidResult()
        {
            var game = new DeliveryGame(Seed);
            Assert.IsNull(game.Result);
            Assert.IsFalse(game.Finished);
            Assert.AreEqual(120f, game.ShiftLeft, 0.001f);

            game.Advance(game.ShiftLength + 2f, Idle);

            Assert.IsTrue(game.Finished);
            Assert.IsNotNull(game.Result);
            Assert.GreaterOrEqual(game.Result.Score, 0);
            Assert.LessOrEqual(game.Result.Score, 100);
            Assert.IsFalse(string.IsNullOrEmpty(game.Result.Summary));
            Assert.IsFalse(string.IsNullOrEmpty(game.Result.Grade));
            Assert.AreEqual(0f, game.ShiftLeft, 0.0001f);
            Assert.AreEqual(game.Delivered, game.Result.Delivered);
            Assert.AreEqual(game.FailedCount, game.Result.FailedOrders);
            Assert.AreEqual(game.IncomeUnits, game.Result.IncomeUnits);

            // 结束后再推进不应改变结果。
            DeliveryResult frozen = game.Result;
            game.Step(Dt, new DeliveryInput { X = 1f, Boost = true, Interact = true });
            Assert.IsTrue(game.Finished);
            Assert.AreSame(frozen, game.Result);
        }

        [Test]
        public void DeliveringMoreOrders_ScoresHigherThanIdling()
        {
            var idleGame = new DeliveryGame(Seed);
            var busyGame = new DeliveryGame(Seed);

            for (int i = 0; i < 3; i++)
                DeliverOne(busyGame);
            Assert.GreaterOrEqual(busyGame.Delivered, 2);
            Assert.Greater(busyGame.IncomeUnits, 0L);

            idleGame.Advance(idleGame.ShiftLength + 2f, Idle);
            busyGame.Advance(busyGame.ShiftLength + 2f, Idle);
            Assert.IsTrue(idleGame.Finished);
            Assert.IsTrue(busyGame.Finished);

            Assert.GreaterOrEqual(busyGame.Result.Score, idleGame.Result.Score);
            Assert.Greater(busyGame.Result.IncomeUnits, idleGame.Result.IncomeUnits);
            Assert.Greater(busyGame.Result.Delivered, idleGame.Result.Delivered);
        }

        // ===== 测试工具 =====

        /// <summary>用传送 + 交互送掉一单（可能顺路取到另一单），返回送掉的单数增量由 Delivered 断言。</summary>
        static void DeliverOne(DeliveryGame game)
        {
            int deliveredBefore = game.Delivered;
            DeliveryOrder target = game.Target;
            Assert.IsNotNull(target, "班次里应该有进行中的订单");

            game.Rider.Position = target.Pickup;
            game.Step(Dt, new DeliveryInput { Interact = true });

            DeliveryOrder carrying = FirstCarrying(game);
            if (carrying == null)
            {
                game.Step(Dt, Idle);
                game.Rider.Position = target.Pickup;
                game.Step(Dt, new DeliveryInput { Interact = true });
                carrying = FirstCarrying(game);
            }
            Assert.IsNotNull(carrying, "在取餐点应该能取到餐");

            game.Step(Dt, Idle);
            game.Rider.Position = carrying.Drop;
            game.Step(Dt, new DeliveryInput { Interact = true });
            Assert.AreEqual(deliveredBefore + 1, game.Delivered, "在送达点应该能交付");
        }

        static DeliveryOrder FirstCarrying(DeliveryGame game)
        {
            for (int i = 0; i < game.Orders.Count; i++)
            {
                DeliveryOrder order = game.Orders[i];
                if (order.Status == DeliveryOrderStatus.Carrying)
                    return order;
            }
            return null;
        }

        static void AssertOutsideBlocks(DeliveryGame game)
        {
            DeliveryPoint position = game.Rider.Position;
            for (int i = 0; i < game.Blocks.Count; i++)
            {
                DeliveryBlock block = game.Blocks[i];
                bool inside = position.X > block.X && position.X < block.X + block.W
                    && position.Y > block.Y && position.Y < block.Y + block.H;
                Assert.IsFalse(inside, "骑手进了建筑内部：block " + i);
            }
        }
    }
}
