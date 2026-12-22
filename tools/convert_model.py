"""Rebuild the bundled Windows-compatible U²-Netp from the upstream ONNX.
This is an optional maintainer tool. Requires onnx, numpy and onnxruntime.
The original weights are unchanged. Fixed 320px shapes let us express the
half-pixel bilinear resampling as two separable linear maps on older WinML.
"""
from pathlib import Path
import hashlib
import sys
import tempfile
import numpy as np
import onnx
from onnx import helper, numpy_helper
import onnxruntime as ort

src = Path(sys.argv[1])
assert hashlib.sha256(src.read_bytes()).hexdigest() == '309c8469258dda742793dce0ebea8e6dd393174f89934733ecc8b14c76f4ddd8'
dest = Path(__file__).resolve().parents[1] / 'assets' / 'u2netp.onnx'
options = ort.SessionOptions()
options.graph_optimization_level = ort.GraphOptimizationLevel.ORT_ENABLE_BASIC
with tempfile.TemporaryDirectory() as tmp:
    options.optimized_model_filepath = str(Path(tmp) / 'static.onnx')
    original = ort.InferenceSession(str(src), options, providers=['CPUExecutionProvider'])
    model = onnx.shape_inference.infer_shapes(onnx.load(options.optimized_model_filepath))

graph = model.graph
shapes = {v.name: [d.dim_value for d in v.type.tensor_type.shape.dim]
          for v in list(graph.value_info) + list(graph.output)}
nodes, constants = [], {}
for node in graph.node:
    x, y = node.input[0], node.output[0]
    if node.op_type == 'Resize':
        a, b = shapes[x][2], shapes[y][2]
        assert a == shapes[x][3] and b == shapes[y][3]
        u = np.clip((np.arange(b)+0.5)*a/b - 0.5, 0, a-1)
        weights = np.maximum(0, 1 - abs(u[:,None] - np.arange(a))).astype(np.float32)
        key = f'linear_{a}_{b}'
        constants[key] = numpy_helper.from_array(weights[None,None], key)
        constants[key+'_T'] = numpy_helper.from_array(weights.T.copy()[None,None], key+'_T')
        nodes.append(helper.make_node('MatMul', [x,key+'_T'], [y+'_x'], name=node.name+'_x'))
        nodes.append(helper.make_node('MatMul', [key,y+'_x'], [y], name=node.name+'_y'))
    elif node.op_type == 'MaxPool':
        assert shapes[x][2] % 2 == 0
        nodes.append(helper.make_node('MaxPool', [x], [y], kernel_shape=[2,2], strides=[2,2], name=node.name))
    else:
        nodes.append(node)
used = {s for n in nodes for s in n.input}
init = [w for w in graph.initializer if w.name in used] + list(constants.values())
out = helper.make_model(helper.make_graph(nodes, 'U2NetP_WinML', graph.input, [graph.output[0]], init),
                        opset_imports=[helper.make_opsetid('',9)], producer_name='SproutPet tools')
out.ir_version = 5
onnx.checker.check_model(out)
test = np.random.default_rng(712).standard_normal((1,3,320,320)).astype(np.float32)
ref = original.run(None, {graph.input[0].name:test})[0]
candidate = ort.InferenceSession(out.SerializeToString(), providers=['CPUExecutionProvider'])
got = candidate.run(None, {graph.input[0].name:test})[0]
delta = np.abs(ref-got)
print(f'Max mask error {delta.max():.8f}, mean {delta.mean():.8f}')
assert np.isfinite(got).all() and delta.max() < 0.001
onnx.save(out, dest)
