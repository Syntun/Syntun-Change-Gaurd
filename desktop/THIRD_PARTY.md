# Components and sources

The portable Windows release includes the application, embedded CPython, model and CPU inference libraries. CPython's license is in runtime/LICENSE.txt. Dependency licenses and notices are under runtime/Lib/site-packages, with each distribution. The source checkout also supports Setup.bat.


- Base model: intfloat/multilingual-e5-small, MIT. https://huggingface.co/intfloat/multilingual-e5-small
- ONNX conversion: Xenova/multilingual-e5-small. https://huggingface.co/Xenova/multilingual-e5-small
- Downloaded revision: 761b726dd34fb83930e26aab4e9ac3899aa1fa78. Sizes and SHA-256 hashes are in backend/model_manifest.json.
- ONNX Runtime: Microsoft, MIT. https://github.com/microsoft/onnxruntime
- Tokenizers: Hugging Face, Apache-2.0. https://github.com/huggingface/tokenizers
- NumPy: BSD-3-Clause. https://numpy.org/doc/stable/license.html
- Python: PSF license. https://docs.python.org/3/license.html
- .NET Framework: Microsoft runtime and reference assemblies, subject to their own terms. https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48

Encoding follows the base model's documented query prefix for semantic similarity, masked mean pooling and L2 normalization. Both the text and topic examples use the query prefix. Similarity scores are not probabilities. Model quality and quantization may vary by language, wording and batching.
