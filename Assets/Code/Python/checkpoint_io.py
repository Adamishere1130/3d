import json


def save(path, obj):
    # 写完以后才替换旧文件，Unity 不会读到一半的 JSON。
    temp = path.with_name(path.name + "~")
    temp.write_text(json.dumps(obj, ensure_ascii=False, allow_nan=False), encoding="utf-8")
    temp.replace(path)
