// 连接移动算法与 Unity。算法计算想走多远，CharacterController 决定碰到墙后实际能走多远。

using UnityEngine;

internal sealed class PlayerMovement
{
    // motor 控制身体碰撞，eyes 是相机的位置和朝向。分开后，抬头不会让角色往天上走。
    readonly CharacterController motor;
    readonly Transform eyes;
    readonly RecoilAlgorithm recoil = new();
    // center 保存不探头时眼睛相对身体的位置，避免来回探头产生累积偏差。
    readonly Vector3 center;
    readonly MovementAlgorithm movement = new();
    float pitch, lean;

    // 与类同名且没有返回类型的是构造方法。new PlayerMovement 时运行一次。
    public PlayerMovement(CharacterController body, Transform camera)
    {
        motor = body;
        eyes = camera;
        center = eyes.localPosition;
    }

    // 每次重开都要复位身体、相机和内部速度，否则上一局的跳跃或后坐力可能延续。
    public void Reset()
    {
        recoil.Reset();
        // 临时关闭控制器，直接传送到出生点。Quaternion.identity 表示没有额外旋转。
        motor.enabled = false;
        motor.transform.SetPositionAndRotation(new(0,.02f,-3),Quaternion.identity);
        motor.enabled = true;
        eyes.localRotation = Quaternion.identity;
        eyes.localPosition = center;
        movement.Reset();
        pitch = lean = 0;
    }

    // 开枪事件每次调用一次。先生成左右偏移和上跳样本，再交给可单独测试的算法。
    public void ApplyRecoil(float vertical, float horizontal)
        => recoil.Fire(vertical, horizontal, Random.Range(-1f, 1f), Random.Range(.93f, 1.07f));

    // Tick 是自定义的每帧处理方法，由 FPSRange.Step 调用。dt 的单位是秒。
    public void Tick(PlayerControls input, float speed, float sensitivity, float dt)
    {
        // 顺序很重要，先转身再移动，最后从移动后的位置检查探头空间。
        Turn(input, sensitivity, dt);
        Move(input, speed, dt);
        Lean(input.Lean, dt);
    }

    void Turn(PlayerControls input, float sensitivity, float dt)
    {
        // 先按灵敏度换算鼠标角度，再把枪口上跳和自动回正叠加进去。
        var delta = LookAlgorithm.MouseDelta(input.Look, sensitivity, input.Aim);
        delta = recoil.Tick(delta, pitch, dt);
        // 左右看转动整个身体，上下看只记录俯仰角，最后和探头倾斜一起应用到眼睛。
        motor.transform.Rotate(0,delta.x,0);
        pitch = LookAlgorithm.Pitch(pitch, delta.y);
    }

    void Move(PlayerControls input, float speed, float dt)
    {
        // TransformDirection 把角色自己的前方转换为场景中的方向，所以转身后 W 仍向面前走。
        var direction = motor.transform.TransformDirection(input.Move);
        // Move 接收本帧位移。Displacement 已经乘过时间，这里不能再乘一次。
        motor.Move(movement.Displacement(direction, speed, input.Sprint,
            motor.isGrounded, input.Jump, dt));
    }

    // 探头只让相机侧移和倾斜，角色碰撞体仍留在原处。
    void Lean(float direction,float dt)
    {
        var body = motor.transform;
        // TransformPoint 把身体坐标中的眼睛位置转换成物理检测需要的世界坐标。
        var origin = body.TransformPoint(center);
        var offset = LookAlgorithm.LeanOffset(lean, direction, dt);
        float distance = offset.magnitude;
        // 想象从眼睛沿探头方向推一个小球。撞墙时 out var hit 会接收距离等信息。
        if(distance > .0001f && Physics.SphereCast(origin,.105f,body.TransformDirection(offset.normalized),
            out var hit,distance+.015f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
        {
            // 预留 0.015 米空隙。Clamp01 把可移动比例限制在 0 到 1，避免穿墙或反向移动。
            offset *= Mathf.Clamp01((hit.distance-.015f)/distance);
        }
        // 保存真正移动到的位置，下一帧从这里继续。Euler 用三个角度构造旋转。
        lean = offset.x;
        eyes.localPosition = center + offset;
        eyes.localRotation = Quaternion.Euler(pitch,0,LookAlgorithm.Roll(lean));
    }
}
