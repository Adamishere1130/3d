// 模型的输入约定。录制和推理共用同一段观察代码，避免 Python 学到的列与游戏传入的列错位。
using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.InferenceEngine;

internal static class PlayerObservation
{
    // 每个输入占一个浮点数。目标坐标相对相机，速度和位置是世界坐标。
    public const string Columns = "dt_s,before_x,before_y,before_z,vx,vy,vz,before_yaw,before_pitch," +
        "before_grounded,before_lean_m,before_ammo,before_reload,before_zoom,capacity," +
        "active_count,visible_count,has_target,relative_x,relative_y,relative_z,distance_m," +
        "error_yaw_deg,error_pitch_deg,optic_id,muzzle_id,grip_id,mag_id,side_id," +
        "rpm,recoil_pct,horizontal_pct,mobility_pct,ads_ms,reload_s,fov_deg,sensitivity";
    public static readonly int Count = Columns.Split(',').Length;
    public const string Actions = "move_x,move_z,sprint,jump,lean,mouse_dx,mouse_dy,aim,trigger,reload_key";

    // 返回离准星最近且中心可见的靶子编号。-1 表示没有，绝不使用本帧射击结果。
    public static int Capture(float[] values, CharacterController body, Camera camera,
        RangeWeapon weapon, List<Transform> targets, float dt, float sensitivity)
    {
        var eye = camera.transform;
        int active = 0, visible = 0, focus = -1;
        float best = -1;
        Vector3 relative = Vector3.zero;
        for (int i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (!target.gameObject.activeInHierarchy) continue;
            active++;
            var screen = camera.WorldToViewportPoint(target.position);
            if (screen.z <= 0 || screen.x < 0 || screen.x > 1 || screen.y < 0 || screen.y > 1) continue;
            // 检查相机到靶心的第一处碰撞，墙或另一只靶子都可能遮挡它。
            Vector3 offset = target.position - eye.position;
            if (!Physics.Raycast(eye.position, offset.normalized, out var hit, offset.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.transform != target) continue;
            visible++;
            float alignment = Vector3.Dot(eye.forward, offset.normalized);
            if (alignment <= best) continue;
            best = alignment;
            focus = i;
            relative = eye.InverseTransformDirection(offset);
        }

        // 逐项填写可复用数组，顺序要与上面的 Columns 一致。
        int j = 0;
        var p = body.transform.position;
        var v = body.velocity;
        var stats = weapon.Kit.Stats;
        values[j++] = dt;
        values[j++] = p.x; values[j++] = p.y; values[j++] = p.z;
        values[j++] = v.x; values[j++] = v.y; values[j++] = v.z;
        values[j++] = body.transform.eulerAngles.y;
        values[j++] = Mathf.DeltaAngle(eye.localEulerAngles.x, 0);
        values[j++] = body.isGrounded ? 1 : 0;
        values[j++] = eye.localPosition.x;
        values[j++] = weapon.Ammo;
        values[j++] = weapon.Reloading ? 1 : 0;
        values[j++] = weapon.Aim;
        values[j++] = weapon.Capacity;
        values[j++] = active;
        values[j++] = visible;
        values[j++] = focus >= 0 ? 1 : 0;
        values[j++] = relative.x; values[j++] = relative.y; values[j++] = relative.z;
        values[j++] = relative.magnitude;
        // 正值表示靶子在准星右边或上方。没有目标时用 0 占位，先看 has_target。
        values[j++] = Mathf.Atan2(relative.x, relative.z) * Mathf.Rad2Deg;
        values[j++] = Mathf.Atan2(relative.y, new Vector2(relative.x, relative.z).magnitude) * Mathf.Rad2Deg;
        for (int slot = 0; slot < 5; slot++) values[j++] = weapon.Kit.SlotIndex(slot);
        values[j++] = stats.Rpm;
        values[j++] = stats.Recoil;
        values[j++] = stats.Horizontal;
        values[j++] = stats.Mobility;
        values[j++] = stats.AdsMs;
        values[j++] = stats.Reload;
        values[j++] = camera.fieldOfView;
        values[j++] = sensitivity;
        return focus;
    }
}

// Unity 用 CPU 跑一次模型。输出只交给调用者，不会接管玩家操作。使用完要 Dispose。
internal sealed class PlayerModel : IDisposable
{
    readonly Worker worker;
    public PlayerModel(ModelAsset asset)
    {
        var model = ModelLoader.Load(asset);
        if (model.inputs.Count != 1 || model.outputs.Count != 1)
            throw new ArgumentException("需要一个状态输入和一个动作输出。");
        worker = new Worker(model, BackendType.CPU);
    }

    // 输入形状为一行状态，输出为一行十个动作值。归一化等算法应包含在你导出的模型内。
    public float[] Predict(float[] state)
    {
        if (state.Length != PlayerObservation.Count) throw new ArgumentException("状态列数有误。");
        using var input = new Tensor<float>(new TensorShape(1, state.Length), state);
        worker.Schedule(input);
        var output = worker.PeekOutput() as Tensor<float>;
        if (output == null || output.shape.rank != 2 || output.shape[0] != 1 || output.shape[1] != 10)
            throw new ArgumentException("模型需要输出形状 [1,10] 的 float32。");
        using var copy = output.ReadbackAndClone();
        var result = copy.DownloadToArray();
        foreach (float x in result)
            if (float.IsNaN(x) || float.IsInfinity(x)) throw new ArithmeticException("模型输出不是有限数。");
        return result;
    }

    public void Dispose() => worker.Dispose();
}
