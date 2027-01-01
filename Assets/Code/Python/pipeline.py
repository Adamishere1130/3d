"""C# 自动调用的入口。也可以在终端运行 python pipeline.py --rounds 目录。"""
import argparse
import json
from pathlib import Path
import traceback

from robot_memory import single_writer, sync
from duel_learning import learn_duels
from analysis import write_reports
from data_loader import FEATURES, ACTIONS, load_rounds

ROOT = Path(__file__).resolve().parent
# 从 Assets/Code/Python 向上三级回到项目根目录。输出目录放在 Assets 外，避免 Unity 反复导入。
# 数据清单放到 Assets 下，日志、临时模型和虚拟环境仍留在工程外层。
DATA = ROOT.parents[1] / "Data"
OUTPUT = ROOT.parents[2] / "Python" / "output"


def export_model(model, example, destination):
    """先验证模型，再原子替换候选文件。导出失败时保留上次可用的结果。"""
    import onnx
    import torch

    model = model.cpu().eval()
    with torch.no_grad():
        result = model(example)
        if (not isinstance(result, torch.Tensor) or result.dtype != torch.float32
                or tuple(result.shape) != (1, len(ACTIONS)) or not torch.isfinite(result).all()):
            raise ValueError("模型输出必须是一行 10 个有限的 float32 数值")
        temporary = destination.with_suffix(".tmp")
        torch.onnx.export(model, example, str(temporary), input_names=["state"],
                          output_names=["actions"], opset_version=15, dynamo=False)
        graph = onnx.load(str(temporary))
        onnx.checker.check_model(graph)
        if len(graph.graph.input) != 1 or len(graph.graph.output) != 1:
            raise ValueError("模型必须使用一个输入和一个输出")
        temporary.replace(destination)


def main(folder, self_play=False):
    # 保存索引和列名，无需在工程里复制一整套原始录像数据。
    OUTPUT.mkdir(parents=True, exist_ok=True)
    # 机器人先独立完成复盘，不依赖玩家的 PyTorch 环境。
    memory = sync(folder.parent)
    learn_duels(folder.parent / "DuelRounds", DATA / "Processed" / "Duel", OUTPUT / "duel_v1.json", memory)
    # 仅自战时真人数据没有改变，无需逐帧重建真人复盘或训练可选的模仿模型。
    if self_play:
        return
    import algorithm
    index, history, batches = [], [], []
    if algorithm.TRAINING_ENABLED:
        import torch
    for data in load_rounds(folder):
        if data["schema"] == 1:
            history.append(data)
            continue
        index.append({**{k: v for k, v in data.items() if k not in ("x", "y")}, "frames": len(data["x"])})
        if algorithm.TRAINING_ENABLED:
            for key in ("x", "y"):
                data[key] = torch.tensor(data[key], dtype=torch.float32)
            batches.append(data)
    manifest = {"folder": str(folder), "features": FEATURES, "actions": ACTIONS, "rounds": index, "legacy_history": history}
    # 旧版记录也能统计命中率，但只有新版包含训练所需的输入列。
    games = index + history
    shots = sum(game["shots"] for game in games)
    hits = sum(game["hits"] for game in games)
    manifest.update(games=len(games), frames=sum(game["frames"] for game in index),
                    shots=shots, hits=hits, accuracy_pct=round(100 * hits / shots, 2) if shots else 0)
    processed = DATA / "Processed"
    processed.mkdir(parents=True, exist_ok=True)
    # 文件写完才替换，避免 C# 读到半份 JSON。
    temp = processed / "dataset.json~"
    temp.write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
    temp.replace(processed / "dataset.json")
    # 复盘与训练开关独立。先生成可查看的报告，再决定要不要启动训练。
    stats = write_reports(folder, processed, games)
    print(f"复盘完成，共 {stats['games']} 局，移动 {stats['distance']} 米。")
    print(f"旧版历史 {len(history)} 局，缺少动作前观测，不进入训练。")
    print(f"已导入 {len(index)} 局，共 {sum(r['frames'] for r in index)} 帧。")
    if not algorithm.TRAINING_ENABLED:
        print("玩家模仿训练未启用，单挑强化学习独立运行。")
        return
    if not batches:
        print("等待第一局有效数据。")
        return
    model = algorithm.train(batches)
    export_model(model, batches[0]["x"][:1], OUTPUT / "PlayerAI.onnx")
    print("候选模型已导出，等待 Unity 验证。")


if __name__ == "__main__":
    # 日志重定向由 C# 调用时启用，手动运行则直接显示在终端。
    import contextlib
    parser = argparse.ArgumentParser()
    parser.add_argument("--rounds", type=Path, default=DATA / "DuelRounds")
    parser.add_argument("--log", type=Path)
    parser.add_argument("--self-play",action="store_true")
    options = parser.parse_args()
    with single_writer(OUTPUT):
        if options.log is None:
            main(options.rounds, options.self_play)
        else:
            with options.log.open("w", encoding="utf-8") as log, contextlib.redirect_stdout(log), contextlib.redirect_stderr(log):
                try:
                    main(options.rounds, options.self_play)
                    print("SYNC_OK")
                except Exception:
                    traceback.print_exc()
                    raise SystemExit(1)
    
