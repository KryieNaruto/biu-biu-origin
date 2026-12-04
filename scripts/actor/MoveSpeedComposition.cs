namespace Game.Actor;

/// <summary>移速合成的唯一口径：基础速度 × 生成期倍率 × 数值包倍率。走路 / 冲刺 / HUD 共用。</summary>
public static class MoveSpeedComposition
{
	public static float Compose(float baseSpeed, float scaleMul, float statMul)
	{
		float speed = float.IsFinite(baseSpeed) && baseSpeed > 0f ? baseSpeed : 0f;
		float scale = float.IsFinite(scaleMul) && scaleMul > 0f ? scaleMul : 1f;
		float stat = float.IsFinite(statMul) && statMul > 0f ? statMul : 1f;
		return speed * scale * stat;
	}
}