using System;
using System.Collections.Generic;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NVector3 = System.Numerics.Vector3;

namespace BiuBiuOrigin.Tests.Content.Factory
{
	/// <summary>
	/// <b>「基础物件抽象」运行时层验收用例组</b>：内容索引、铸造工厂、弹道推进。
	/// <para>
	/// <b>为什么这些用例是这一层的全部证据</b>：本层对外只承诺两件事 ——
	/// ① 内容表能把"这一帧该用哪个 def"解析成一个 <c>int</c>；
	/// ② 铸造工厂把 def id 变成实体组件集合；
	/// ③ 「武器射子弹 / 武器射怪物 / 子弹爆炸再射子弹」是<b>同一段工厂代码</b>，差别只在数据。
	/// 下面每个用例只钉住其中一条，失败时能直接指到具体承诺。
	/// </para>
	/// <para>
	/// <b>为什么能在没有 Godot 的进程里跑</b>：本层（<c>scripts/combat/**</c>）不 <c>using Godot</c>（J4），
	/// 只依赖 <c>Game.Core.Ecs</c> + <c>Game.Core.Content</c>，所以测试工程可以把源码直接编译进来，
	/// 与引擎彻底解耦 —— 一旦有人往本层里加引擎类型，测试工程会先编译失败。
	/// </para>
	/// </summary>
	[TestClass]
	public sealed class CombatFactoryTests
	{
		// ─────────────────────────────────────────────────────────────
		// 共享夹具：一套最小的"武器 → 子弹"内容表
		// ─────────────────────────────────────────────────────────────

		/// <summary>固定随机源（工厂契约里的随机项读它；恒 0.5 让结果可手算）。</summary>
		private static readonly FakeRandom Random = new FakeRandom(0.5f);

		/// <summary>建一份内容表：手枪 + 手枪子弹（+ 可选：怪物、爆炸子弹）。</summary>
		private static ContentIndex BuildIndex(bool withMonster = false, bool withExplosion = false)
		{
			var index = new ContentIndex { Name = "test" };

			// 契约的 ObjectDefId 必须指向"契约属于哪个物件"（半径 / 渲染都挂在物件那一行）。
			// 写成 0 是错的：ContentIndex 的哈希查找以 0 作为「未设置」的哨兵，查询会静默失败。
			int pistolHash = ContentHash.Fnv1a32("weapon_pistol");
			int bulletHash = ContentHash.Fnv1a32("bullet_pistol");

			var pistolBullet = new ProjectileContract(
				id: 201,
				defId: "bullet_pistol",
				objectDefId: bulletHash,
				motion: ProjectileMotionKind.Straight,
				hitPolicy: ProjectileHitPolicy.Single,
				onExpire: ProjectileDeath.None,
				speed: 20f,
				lifetime: 1f,
				damage: 5f,
				radius: 0.1f);

			var pistolWeapon = new WeaponContract(
				id: 101,
				defId: "weapon_pistol",
				objectDefId: pistolHash,
				trigger: WeaponTrigger.Auto,
				delivery: WeaponDelivery.Projectile,
				aim: WeaponAimKind.AimPoint,
				projectile: ContentRef.To("bullet_pistol"),
				fireDelay: 0.2f);

			// 子弹物件必须先注册：契约里引用的子弹得在表里。
			var bulletArchetype = new ObjectArchetype(
				id: "bullet_pistol",
				capabilities: ObjectCapability.Projectile,
				projectileContract: pistolBullet);
			index.RegisterObject(bulletArchetype);

			var pistol = new ObjectArchetype(
				id: "weapon_pistol",
				capabilities: ObjectCapability.Actor | ObjectCapability.Weapon,
				projectile: ContentRef.To("bullet_pistol"),
				weaponContract: pistolWeapon);
			index.RegisterObject(pistol);

			if (withMonster)
			{
				var monster = new ObjectArchetype(
					id: "monster_grunt",
					capabilities: ObjectCapability.Actor,
					radius: 0.4f,
					height: 1.2f);
				index.RegisterObject(monster);
			}

			if (withExplosion)
			{
				var shard = new ProjectileContract(
					id: 202,
					defId: "bullet_shard",
					objectDefId: ContentHash.Fnv1a32("bullet_shard"),
					onExpire: ProjectileDeath.None,
					speed: 10f,
					lifetime: 0.5f,
					damage: 2f,
					radius: 0.1f);
				index.RegisterObject(new ObjectArchetype("bullet_shard", ObjectCapability.Projectile, projectileContract: shard));

				var bomb = new ProjectileContract(
					id: 203,
					defId: "bullet_bomb",
					objectDefId: ContentHash.Fnv1a32("bullet_bomb"),
					onExpire: ProjectileDeath.SpawnProjectile,
					maxChainDepth: 3,
					onExpireProjectile: ContentRef.To("bullet_shard"),
					speed: 8f,
					lifetime: 0.3f,
					damage: 9f,
					radius: 0.3f);
				index.RegisterObject(new ObjectArchetype("bullet_bomb", ObjectCapability.Projectile, projectileContract: bomb));
			}

			return index;
		}

		/// <summary>建一套世界 + 工厂。</summary>
		private static (World World, ContentIndex Index, EcsObjectFactory Factory)
			BuildRig(ContentIndex index)
		{
			var world = new World(chunkCapacity: 64);
			var spawner = new ContentSpawner(world, index);
			var factory = new EcsObjectFactory(spawner, index, Random);

			return (world, index, factory);
		}

		// ─────────────────────────────────────────────────────────────
		// ① 内容表：重复 id 必须炸，越界查询必须返回 null（不抛）
		// ─────────────────────────────────────────────────────────────

		[TestMethod]
		public void ContentIndex_DuplicateIdThrowsChinese_OutOfRangeReturnsNull()
		{
			var index = new ContentIndex();
			var archetype = new ObjectArchetype("dup_thing", ObjectCapability.Actor);
			index.RegisterObject(archetype);

			// 为什么必须抛：Excel 的 id 列重复是策划的常见笔误；静默取后者会让"改了表没生效"变成玄学。
			var ex = Assert.ThrowsExactly<ContentException>(() => index.RegisterObject(
				new ObjectArchetype("dup_thing", ObjectCapability.Actor)));
			Assert.IsTrue(ex.Message.Contains("重复"), "异常信息必须点明是重复注册，实际：" + ex.Message);

			// 为什么越界返回 null 而不是抛：内容不是加载期失败的（热重载 / 数据缺失），
			// 运行期每帧都可能查一次，抛异常会把"某颗子弹没数据"升级成"整个游戏崩掉"。
			Assert.IsNull(index.GetObject(999));
			Assert.IsNull(index.GetObject(ContentIndex.NoneSlot));
			Assert.IsNull(index.GetWeapon(999));
			Assert.IsNull(index.GetProjectile(999));

			// 槽位解析是纯 int 查表（热路径）：不认识的 id 给 NoneSlot，绝不抛。
			Assert.AreEqual(ContentIndex.NoneSlot, index.ObjectSlotOf("does_not_exist"));
			Assert.AreEqual(ContentIndex.NoneSlot, index.ProjectileSlotOf("does_not_exist"));
		}

		// ─────────────────────────────────────────────────────────────
		// ③ 武器射出怪物：同一个工厂，只因为 Delivery=SpawnActor 就走了"造人"分支
		// ─────────────────────────────────────────────────────────────

		[TestMethod]
		public void Factory_WeaponSpawnsActor_ProducesHurtboxEntity()
		{
			var index = BuildIndex(withMonster: true);
			var (world, _, factory) = BuildRig(index);

			var summonWeapon = new WeaponContract(
				id: 103,
				defId: "weapon_summon",
				objectDefId: 0,
				delivery: WeaponDelivery.SpawnActor,
				actor: ContentRef.To("monster_grunt"));
			index.RegisterWeapon(summonWeapon);
			int summonSlot = index.WeaponSlotOf("weapon_summon");

			var request = new CastRequest(
				source: Entity.None,
				origin: new NVector3(1f, 0f, 2f),
				aimDirection: NVector3.UnitZ,
				team: TeamId.Enemy,
				weaponSlotId: summonSlot,
				manaAvailable: 1f);

			Assert.IsTrue(factory.TryCast(in request, out Entity produced));
			world.Commands.Flush();

			// ★ 这就是"高自由度拼装"的证据：这段调用与上面"射子弹"完全一样，
			//   差别只在数据里 Delivery 那一列 —— C# 里没有第二个 SpawnMonster() 方法。
			Assert.IsTrue(world.IsAlive(produced));
			Assert.IsTrue(world.Has<Hurtbox>(produced), "被射出的怪物必须是一个能被命中检测看见的角色实体");
			// 「是不是子弹」由能力决定：角色有 IncomingDamage（能挨打），子弹没有。
			Assert.IsTrue(world.Has<IncomingDamage>(produced), "被射出的怪物必须有受击状态（否则打上去不掉血）");
			Assert.IsFalse(world.Has<ProjectileMotion>(produced), "走造人分支时不该带弹道运动学");

			ref Transform3 transform = ref world.Get<Transform3>(produced);
			Assert.AreEqual(1f, transform.Position.X, 1e-5f, "怪物出生在武器的枪口位置");
			Assert.AreEqual(2f, transform.Position.Z, 1e-5f);
		}

		// ─────────────────────────────────────────────────────────────
		// ④ 子弹爆炸再射子弹：到期派生的第二段，仍是同一个工厂
		// ─────────────────────────────────────────────────────────────

		[TestMethod]
		public void Factory_ProjectileExpirySpawnsSecondProjectile()
		{
			var index = BuildIndex(withExplosion: true);
			var (world, _, factory) = BuildRig(index);

			int bombSlot = index.ProjectileSlotOf("bullet_bomb");
			// ★ 2026-11-11（§26.5）：到期派生现在只看运动学（链深）+ 来源，不再看已废弃的 ProjectileState。
			var motion = new ProjectileMotion { ChainDepth = 0 };

			ProjectileContract bomb = index.GetProjectile(bombSlot)!;
			Assert.IsTrue(factory.TrySpawnDeath(
				bomb,
				position: new NVector3(3f, 0f, 4f),
				direction: NVector3.UnitX,
				team: TeamId.Player,
				state: in motion,
				source: Entity.None,
				sourceWeapon: Entity.None,
				damageType: DamageType.Kinetic,
				produced: out Entity shard));
			world.Commands.Flush();

			Assert.IsTrue(world.IsAlive(shard), "到期派生出的第二段必须真的落地");
			Assert.IsTrue(world.TryGet<ContentSlot>(shard, out ContentSlot shardSlot), "派生子弹必须记录内容槽位");
			Assert.AreEqual(index.ProjectileSlotOf("bullet_shard"), shardSlot.ContractSlot);
			Assert.IsTrue(world.TryGet<ProjectileMotion>(shard, out ProjectileMotion shardMotion));
			Assert.AreEqual(1, shardMotion.ChainDepth, "派生时必须把链深 +1，否则递归没有边界");

			// 链深到顶后必须停下 —— 这条断言防的是"子弹分裂子弹"的无限递归。
			var deepMotion = motion;
			deepMotion.ChainDepth = bomb.MaxChainDepth;
			Assert.IsFalse(factory.TrySpawnDeath(
				bomb, position: NVector3.Zero, direction: NVector3.UnitX,
				team: TeamId.Player, state: in deepMotion, source: Entity.None, sourceWeapon: Entity.None,
				damageType: DamageType.Kinetic, produced: out _),
				"链深达到 maxChainDepth 后必须拒绝再派生");
		}

		// ─────────────────────────────────────────────────────────────
		// ⑤ 弹道推进：位置积分 + 寿命递减 + 到期计数
		// ─────────────────────────────────────────────────────────────

		[TestMethod]
		public void ProjectileMotion_IntegratesPosition_AndCountsExpiry()
		{
			var index = BuildIndex();
			var (world, _, _) = BuildRig(index);

			int bulletSlot = index.ProjectileSlotOf("bullet_pistol");
			var projector = new ProjectileMotionSystem(index, new ProjectileExpireBuffer());
			var pipeline = new SystemPipeline(world);
			pipeline.Add(new LifespanSystem(), 0);
			pipeline.Add(projector, 1);

			Entity live = SpawnProjectileForMotion(world, index, bulletSlot, lifetimeSeconds: 10f,
				velocity: new NVector3(2f, 0f, 0f));

			Entity dying = SpawnProjectileForMotion(world, index, bulletSlot, lifetimeSeconds: 0.05f,
				velocity: NVector3.Zero);

			// 一步 0.1s：位置 +0.2，寿命 -0.1（寿命由 LifespanSystem 递减，推进系统只读）
			// 一步 0.1s：位置 +0.2，寿命 -0.1（寿命由 LifespanSystem 递减，推进系统只读）
			pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, 0.1f);
			world.Commands.Flush();

			ref Transform3 transform = ref world.Get<Transform3>(live);
			Assert.AreEqual(0.2f, transform.Position.X, 1e-5f, "位置必须按 速度 × dt 积分");
			Assert.AreEqual(9.9f, world.Get<Lifespan>(live).RemainingSeconds, 1e-5f);

			Assert.AreEqual(2, projector.AdvancedLastFrame, "两颗子弹本步都应被推进");
			Assert.AreEqual(0, projector.DroppedPending, "本轮到期行为是 None，不该有任何投递丢弃");

			// dying 初始寿命 0.05 < dt(0.1)：本步 LifespanSystem 先减到 -0.05，
			// 推进系统随后读到 RemainingSeconds <= 0 ⇒ 判定到期。
			// 帧顺序就是语义：**先递减、后判定**（与 ARCH §26.4 的 IncomingDamage→HitDetection 同理）。
			Assert.AreEqual(1, projector.ExpiredLastFrame, "寿命归零的那颗必须被记为到期");
			Assert.IsTrue(world.Get<DeathState>(dying).IsDead, "寿命归零必须判定死亡");

			// 再推两步：dying 已经死了，不再被推进，也不会重复计到期。
			pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, 0.1f);
			world.Commands.Flush();
			pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, 0.1f);
			world.Commands.Flush();
			Assert.AreEqual(0, projector.ExpiredLastFrame, "已死子弹不会重复计到期");
			// 第一个 0.1s 时两颗都还活着（被推进 2 次）；此后 dying 已死，只有 live 继续被推进。
			Assert.AreEqual(4, projector.TotalAdvanced, "2 次（第一步两颗）+ 1 次 + 1 次（后两步只剩活的那颗）");
		}

		/// <summary>
		/// 造一颗参与推进的子弹：运动学 + 速度 + 位置 + 寿命 + 内容槽位 + 死亡初值。
		/// <para>内核 <c>Create</c> 只到 3 元泛型，其余在这里补齐（Flush 之前仍是同一次提交窗口）。</para>
		/// </summary>
		private static Entity SpawnProjectileForMotion(
			World world, ContentIndex index, int projectileSlot, float lifetimeSeconds, NVector3 velocity)
		{
			ProjectileContract contract = index.GetProjectile(projectileSlot)!;
			Entity bullet = world.Create(
				new ProjectileMotion
				{
					Mode = contract.Motion,
					BaseSpeed = contract.Speed > 0f ? 1f : 0f,
					LaunchDirection = NVector3.UnitX,
				},
				new Velocity { Linear = velocity, Angular = NVector3.Zero },
				new Transform3 { Position = NVector3.Zero, Rotation = System.Numerics.Quaternion.Identity, Scale = NVector3.One });
			world.Set(bullet, new Lifespan
			{
				RemainingSeconds = lifetimeSeconds,
				TotalSeconds = lifetimeSeconds,
				ExpireCause = DeathCause.Expired,
			});
			world.Set(bullet, new ContentSlot
			{
				ObjectSlot = ContentSlot.NoSlot,
				ContractSlot = projectileSlot,
				ContractKind = Capability.ProjectileMotion,
			});
			world.Set(bullet, DeathResolution.Alive(bullet));
			world.Commands.Flush();
			return bullet;
		}

		}
}
