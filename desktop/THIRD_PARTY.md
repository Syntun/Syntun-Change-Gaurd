# Components and sources

The ZIP contains application code and its compiled .NET executable. It does not contain model weights, Python, ONNX Runtime or tokenizers binaries. Setup downloads dependencies into a private environment.

- Base model: intfloat/multilingual-e5-small, MIT. https://huggingface.co/intfloat/multilingual-e5-small
- ONNX conversion: Xenova/multilingual-e5-small. https://huggingface.co/Xenova/multilingual-e5-small
- Downloaded revision: 761b726dd34fb83930e26aab4e9ac3899aa1fa78. Sizes and SHA-256 hashes are in backend/model_manifest.json.
- ONNX Runtime: Microsoft, MIT. https://github.com/microsoft/onnxruntime
- Tokenizers: Hugging Face, Apache-2.0. https://github.com/huggingface/tokenizers
- NumPy: BSD-3-Clause. https://numpy.org/doc/stable/license.html
- Python: PSF license. https://docs.python.org/3/license.html
- .NET Framework: Microsoft runtime and reference assemblies, subject to their own terms. https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48

Encoding follows the base model's documented query prefix for semantic similarity, masked mean pooling and L2 normalization. Both the text and topic examples use the query prefix. Similarity scores are not probabilities. Model quality and quantization may vary by language, wording and batching.
