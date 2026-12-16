# MarkupToPlain — Guía única de ejecución paso a paso

**Documento operativo maestro**  
**Repositorio:** `MarkupToPlain`  
**Ecosistema:** `Crkw.Tools.Text`  
**Objetivo:** dirigir las siguientes peticiones de implementación de forma incremental, inequívoca y verificable.

---

## 1. Cómo utilizar este documento en las siguientes conversaciones

Este documento es la fuente operativa para desarrollar el proyecto. El usuario indicará el identificador de un paso (por ejemplo, `Paso 01`) y adjuntará los archivos fuente actuales que correspondan.

Para cada paso, el asistente deberá:

1. Leer íntegramente los archivos fuente adjuntos y comprobar su estado real antes de proponer cambios.
2. Leer este documento y respetar el alcance exacto del paso solicitado.
3. No asumir que el repositorio conserva rutas, clases, métodos o firmas que no aparezcan en los archivos actuales.
4. Si la implementación real difiere de las rutas previstas aquí, identificar la diferencia y adaptar el inventario de archivos sin duplicar clases ni crear estructuras paralelas.
5. Entregar el contenido completo de cada archivo nuevo o modificado, no fragmentos incompletos ni instrucciones del tipo «añade esto».
6. Indicar de forma separada:
   - archivos que se crean;
   - archivos que se modifican;
   - archivos que se eliminan o renombran, si procede;
   - archivos que sólo se inspeccionan y no cambian.
7. No modificar archivos fuera del paso salvo que sea imprescindible para mantener la compilación. Si ocurre, justificarlo expresamente.
8. Mantener compatibilidad entre proyectos y no inventar dependencias, APIs o versiones.
9. Incluir pruebas del comportamiento nuevo en el mismo paso que el código.
10. Comprobar coherencia de namespaces, referencias de proyecto, paquetes, nullable, analizadores y documentación XML.
11. Aplicar siempre la regla estricta de `try` definida en la sección 4.
12. Terminar con un resumen: objetivo, decisiones, archivos, pruebas realizadas y siguiente paso habilitado.

**Importante:** no se debe declarar que compila ni que las pruebas pasan si no se ha ejecutado realmente `dotnet build` / `dotnet test` con el SDK adecuado. Si el entorno de ejecución no dispone del SDK .NET 11, se indicará claramente y se entregará una lista reproducible de comandos para verificarlo localmente.

### Formato que debe tener cada entrega de paso

- `Paso N — Nombre`
- `Objetivo`
- `Estado inicial comprobado`
- `Archivos nuevos`
- `Archivos modificados`
- `Archivos eliminados/renombrados` (si los hay)
- `Implementación completa`
- `Pruebas añadidas/actualizadas`
- `Comandos de validación`
- `Resultado real de validación`
- `Resumen y siguiente paso`

No avanzar automáticamente al siguiente paso si el usuario ha pedido revisar o corregir el actual. Si el usuario pide continuar, abordar el siguiente paso desbloqueado.

---

## 2. Estado inicial conocido y archivos de referencia

Se han recibido los siguientes archivos actuales:

| Archivo recibido | Contenido/estado observado |
|---|---|
| `ITextCleaner.cs` | Interfaz pública mínima `ITextCleaner` con `Clean(string content, string extension)`. |
| `MarkupTextCleaner.cs` | Implementación `sealed partial` con tratamientos iniciales para HTML, XML/SVG, JSON, Markdown, RTF, CSV/TSV y YAML/YML. Utiliza expresiones regulares para varias gramáticas. |
| `MarkupToPlain.Core.csproj` | Proyecto `net11.0`, nullable y `AnalysisLevel=latest-all`; genera paquete NuGet; metadatos de paquete, tags, icono y README. |

### 2.1 Hallazgos que deben corregirse o tenerse presentes

- La interfaz actual sólo admite texto ya cargado en memoria y devuelve un `string`; no ofrece diagnósticos, cancelación, detección, lectura/escritura ni conversión entre formatos.
- `MarkupTextCleaner` hace limpieza aproximada, no parsing completo. No se debe ampliar la declaración de soporte estable basándose únicamente en esas expresiones regulares.
- HTML requiere un parser HTML5 real; XML debe preservar estructura; JSON necesita un modelo estructurado; YAML requiere parser conforme a la gramática; CSV debe respetar quoting, escapes y registros multilínea; RTF necesita tratamiento correcto de grupos y controles.
- El `csproj` actual contiene una ruta absoluta local para `MarkupToPlainLogo.png`. Debe reemplazarse por una ruta relativa dentro del repositorio.
- Revisar el `RepositoryUrl`: la URL actualmente indicada termina en `/master`; el metadato de repositorio debe apuntar al repositorio Git, no a una rama.
- Revisar la coherencia entre el idioma neutral, los metadatos, la descripción, las notas de versión y los READMEs bilingües.
- `GeneratePackageOnBuild` puede dificultar builds frecuentes o producir artefactos inesperados; decidir su configuración de forma consciente.
- Los metadatos NuGet no deben anunciar como plenamente soportados formatos que todavía no hayan superado sus criterios de aceptación.
- No se ha recibido en este conjunto el árbol completo de la solución, la CLI, la solución `.slnx`, configuración global ni proyectos de pruebas. No inventar su estado. Cuando sean necesarios, solicitar/leer esos archivos en el paso correspondiente.

### 2.2 Rutas de referencia

Para describir los pasos se utilizará esta estructura objetivo, coherente con el roadmap:

```text
MarkupToPlain/
├── docs/
├── tests/
│   ├── MarkupToPlain.Core.Tests/
│   ├── MarkupToPlain.Formats.Tests/
│   ├── MarkupToPlain.CLI.Tests/
│   └── MarkupToPlain.GoogleWorkspace.Tests/
├── src/
│   ├── MarkupToPlain.Core/
│   ├── MarkupToPlain.Formats/
│   ├── MarkupToPlain.CLI/
│   └── MarkupToPlain.GoogleWorkspace/
├── samples/
├── benchmarks/
├── Directory.Build.props
├── Directory.Packages.props
├── .editorconfig
├── global.json
└── MarkupToPlain.slnx
```

Esta estructura es orientativa. Sólo se crearán los proyectos cuando su responsabilidad esté justificada. Si el repositorio real usa otra ubicación, se conserva su estructura coherente o se migra en un paso específico y controlado.

**Convención de rutas:** las listas de archivos de los pasos utilizan rutas relativas a la raíz del repositorio. Los dos archivos de código actuales se consideran ubicados inicialmente en `src/MarkupToPlain.Core/`. Si el árbol real demuestra otra ubicación, se adapta la ruta conservando el nombre y la responsabilidad.

---

## 3. Objetivo de producto

MarkupToPlain será una biblioteca y herramienta .NET multiplataforma para:

- limpiar y extraer texto;
- inspeccionar e identificar formatos;
- validar documentos;
- normalizar contenido;
- convertir entre formatos de marcado y estructurados;
- convertir documentos de oficina y paquetes;
- aplicar transformaciones configurables;
- procesar archivos, directorios, lotes y flujos;
- exportar documentos Google Workspace mediante API oficial;
- ofrecer una API reutilizable y una CLI automatizable.

La conversión utilizará lectores y escritores desacoplados mediante un modelo intermedio (IR). No se implementará una matriz de conversiones ad hoc ni se afirmará equivalencia semántica donde exista pérdida.

---

## 4. Normas obligatorias de implementación

### 4.1 Estilo y calidad .NET

- Target inicial `net11.0`, sujeto a disponibilidad y compatibilidad real del SDK.
- C# moderno, `Nullable` activado y `AnalysisLevel=latest-all` o el nivel más exigente disponible.
- Warnings tratados como errores cuando sea viable.
- SOLID, alta cohesión, bajo acoplamiento y responsabilidades únicas.
- Métodos y clases pequeños, nombres descriptivos, complejidad ciclomática baja.
- Evitar anidamientos profundos, duplicación y lógica repetida.
- Tipos `sealed` cuando no se requiera herencia.
- `switch` expressions para despachos simples.
- `GeneratedRegex` para expresiones regulares estáticas cuando realmente sean la herramienta adecuada; no utilizar regex para sustituir parsers de gramáticas complejas.
- Documentación XML en APIs públicas.
- Constantes para literales relevantes.
- `CancellationToken` en operaciones asíncronas largas y de E/S.
- Recursos `.resx` para textos de interfaz de la CLI.
- Paquetes centralizados y versiones reproducibles.
- No introducir abstracciones, capas, interfaces o paquetes sin justificación.

### 4.2 Regla estricta para `try`

Cada bloque `try` contendrá exclusivamente **una única llamada u operación susceptible de fallar**. Dentro del bloque no se permiten condiciones, bucles, declaraciones, asignaciones accesorias ni varias operaciones.

Una instanciación que pueda fallar tendrá su propio `try` separado. Los `catch` y la recuperación se mantendrán fuera de la operación protegida. No agrupar varias operaciones en un único `try` por comodidad.

### 4.3 Pruebas

Cada proyecto de producción tendrá un proyecto de pruebas gemelo. Las pruebas deben cubrir, según proceda:

- unitarias;
- integración;
- conformidad;
- golden/snapshot;
- round-trip;
- property-based;
- fuzzing;
- seguridad;
- E2E de CLI;
- integración HTTP/API;
- rendimiento.

No se añadirá un proyecto productivo sin planificar su proyecto de pruebas correspondiente.

### 4.4 Seguridad

- No ejecutar scripts, macros, fórmulas, comandos ni plantillas arbitrarias.
- XML con DTD y entidades externas deshabilitados por defecto.
- HTML parseado, nunca ejecutado ni cargando recursos remotos por defecto.
- Límites de tamaño, profundidad, nodos, tiempo y memoria.
- Protección frente a ZIP bombs, Zip Slip y rutas maliciosas.
- No registrar contenido sensible ni credenciales.
- Credenciales Google fuera del repositorio y almacenadas en almacenes seguros del sistema operativo.

---

# 5. Plan de ejecución por pasos

Los pasos son deliberadamente pequeños. Cada uno tiene un inventario explícito de archivos. Si un paso revela que hace falta dividirlo, se detendrá antes de mezclar responsabilidades y se actualizará este documento.

## BLOQUE A — Línea base y contratos del Core

### Paso 00 — Inventario reproducible y línea base

**Objetivo:** conocer la solución real antes de reorganizarla o cambiar contratos.

**Archivos a inspeccionar:**
- `MarkupToPlain.slnx`
- todos los `*.csproj`
- `global.json`, si existe
- `Directory.Build.props`, `Directory.Build.targets`, `Directory.Packages.props`, si existen
- `.editorconfig`
- todos los archivos `*.cs`
- README y licencia
- estructura de `tests/`, si existe

**Archivos a crear/modificar:** ninguno, salvo que el usuario solicite expresamente corregir un bloqueo de build.

**Tareas:**
1. Inventariar proyectos productivos, proyectos de pruebas, dependencias y referencias.
2. Identificar ubicación real de los tres archivos recibidos.
3. Comprobar target frameworks, SDK, nullable, analizadores y paquetes.
4. Ejecutar o preparar `dotnet --info`, `dotnet restore`, `dotnet build` y `dotnet test`.
5. Registrar fallos preexistentes y deuda técnica.
6. Confirmar cómo se agrupan las soluciones independientes bajo `Crkw.Tools.Text`.

**Cierre:** inventario inequívoco, build/test con resultado real o limitación del entorno documentada. No cambiar comportamiento en este paso.

### Paso 01 — Configuración común y calidad estática

**Objetivo:** fijar las reglas de compilación y análisis de todos los proyectos.

**Archivos nuevos (si no existen):**
- `global.json`
- `Directory.Build.props`
- `Directory.Build.targets` (sólo si hay reglas comunes que lo justifiquen)
- `Directory.Packages.props`
- `.editorconfig`

**Archivos modificados:**
- `MarkupToPlain.slnx` sólo si hay que registrar proyectos o ajustar su organización.
- `*.csproj` existentes para retirar configuración duplicada y consumir configuración central.

**Tareas:**
1. Fijar versión/roll-forward del SDK de forma reproducible.
2. Configurar nullable, análisis, documentación y warnings.
3. Centralizar versiones NuGet.
4. Configurar formato y convenciones C#.
5. Evitar reglas duplicadas o contradictorias.
6. Confirmar que cada proyecto mantiene sus propias necesidades de plataforma.

**Pruebas:** build de toda la solución y análisis estático.

**Cierre:** configuración común documentada y sin degradar proyectos existentes.

### Paso 02 — Corregir metadatos y empaquetado inicial de Core

**Objetivo:** eliminar referencias locales y preparar un paquete NuGet reproducible sin anunciar capacidades inexistentes.

**Archivos modificados:**
- `src/MarkupToPlain.Core/MarkupToPlain.Core.csproj`
- `README.md` del paquete Core, si se decide que Core se distribuye con README propio.
- `LICENSE.txt` o `LICENSE`, sólo si la licencia real requiere normalización.

**Archivos nuevos:**
- `src/MarkupToPlain.Core/MarkupToPlainLogo.png` (si se decide que el icono se incluye dentro del proyecto; utilizar el logo validado).
- `tests/MarkupToPlain.Core.Tests/MarkupToPlain.Core.Tests.csproj`
- archivos iniciales de pruebas del proyecto Core.

**Tareas:**
1. Sustituir la ruta absoluta del icono por una ruta relativa del repositorio.
2. Corregir `RepositoryUrl` y revisar `PackageProjectUrl`.
3. Revisar `PackageReadmeFile`, `PackageIcon`, `PackageTags`, `Description`, `Authors`, `Company`, `NeutralLanguage` y release notes.
4. Evitar duplicar `README.md` en el paquete si no corresponde.
5. Decidir si `GeneratePackageOnBuild` debe estar desactivado durante desarrollo.
6. Crear el proyecto de pruebas gemelo y añadirlo a la solución.
7. Generar `.nupkg` en una carpeta temporal y verificar su contenido.

**Cierre:** pack reproducible, sin rutas locales absolutas ni metadatos engañosos.

### Paso 03 — Contratos de diagnóstico y resultados

**Objetivo:** establecer resultados de operación uniformes.

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Diagnostics/Diagnostic.cs`
- `src/MarkupToPlain.Core/Diagnostics/DiagnosticSeverity.cs`
- `src/MarkupToPlain.Core/Diagnostics/DiagnosticLocation.cs`
- `src/MarkupToPlain.Core/Diagnostics/DiagnosticCodes.cs`
- `src/MarkupToPlain.Core/Conversion/ConversionResult.cs`
- `src/MarkupToPlain.Core/Conversion/ConversionStatus.cs`
- pruebas gemelas correspondientes bajo `tests/MarkupToPlain.Core.Tests/Diagnostics/` y `Conversion/`.

**Archivos modificados:** sólo los necesarios para incorporar los nuevos contratos a la compilación y documentación.

**Tareas:**
1. Definir diagnósticos estables con código, severidad, mensaje, ubicación y sugerencia opcional.
2. Definir resultado con éxito/fracaso, contenido o documento, formato detectado y diagnósticos.
3. Diferenciar error fatal, advertencia y pérdida informativa.
4. No incluir rutas privadas ni contenido sensible innecesario en mensajes.
5. Documentar la API pública.

**Cierre:** tests de construcción, igualdad/estado y casos de error.

### Paso 04 — Descriptores y capacidades de formatos

**Objetivo:** describir formalmente qué formatos se admiten y qué puede hacerse con ellos.

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Formats/FormatDescriptor.cs`
- `src/MarkupToPlain.Core/Formats/FormatCapabilities.cs`
- `src/MarkupToPlain.Core/Formats/FormatStatus.cs`
- `src/MarkupToPlain.Core/Formats/FormatIdentifier.cs`
- pruebas de esos tipos.

**Archivos modificados:** contratos de resultados si necesitan referenciar el descriptor.

**Tareas:**
1. Representar nombre canónico, extensiones, MIME, firma si aplica, estándar/versión y estado.
2. Declarar capacidades de lectura, escritura, validación y limpieza.
3. Distinguir experimental, parcial, estable y retirado.
4. No identificar formatos sólo por extensión.
5. Mantener descriptores inmutables y validados.

**Cierre:** catálogo descriptivo probado, sin parser concreto dentro de Core.

### Paso 05 — Opciones, límites y política de pérdida

**Objetivo:** centralizar opciones validadas y comportamiento ante pérdidas.

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Conversion/ConversionOptions.cs`
- `src/MarkupToPlain.Core/Conversion/LossPolicy.cs`
- `src/MarkupToPlain.Core/Conversion/LossReport.cs`
- `src/MarkupToPlain.Core/Conversion/ConversionProfile.cs`
- pruebas correspondientes.

**Archivos modificados:** `ConversionResult.cs` y descriptores si es necesario.

**Tareas:**
1. Definir `Fail`, `Warn` y `Allow`.
2. Definir límites de bytes, profundidad, nodos y tiempo.
3. Definir perfil TXT y opciones de enlaces, imágenes, notas, metadatos y saltos.
4. Validar opciones al construirlas o antes de ejecutar la operación.
5. No permitir estados contradictorios.

**Cierre:** opciones validadas, tests de límites y política.

### Paso 06 — Contratos de lectores, escritores y validadores

**Objetivo:** permitir añadir formatos sin acoplar Core a librerías concretas.

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Formats/IFormatReader.cs`
- `src/MarkupToPlain.Core/Formats/IFormatWriter.cs`
- `src/MarkupToPlain.Core/Formats/IFormatValidator.cs`
- `src/MarkupToPlain.Core/Formats/IFormatDetector.cs`
- `src/MarkupToPlain.Core/Formats/FormatInput.cs`
- `src/MarkupToPlain.Core/Formats/FormatOutput.cs`
- pruebas de contratos y validaciones.

**Archivos modificados:** `FormatDescriptor.cs`, `ConversionResult.cs` y opciones si lo requieren.

**Tareas:**
1. Diseñar contratos asíncronos con `CancellationToken`.
2. Evitar que Core conozca AngleSharp, YamlDotNet, Markdig u otros parsers.
3. Definir entrada/salida por `Stream` y formatos declarados.
4. Definir propiedad y vida útil de streams con claridad.
5. No crear una interfaz separada por extensión si una interfaz por familia es suficiente.

**Cierre:** contratos pequeños, documentados y probados.

### Paso 07 — Sustituir la interfaz mínima ITextCleaner

**Objetivo:** mantener una ruta de compatibilidad para el uso existente mientras se migra al motor nuevo.

**Archivos modificados:**
- `src/MarkupToPlain.Core/ITextCleaner.cs`
- `src/MarkupToPlain.Core/MarkupTextCleaner.cs`

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Compatibility/LegacyTextCleanerAdapter.cs` (si es necesario para conservar compatibilidad)
- pruebas de compatibilidad en `tests/MarkupToPlain.Core.Tests/Compatibility/`.

**Tareas:**
1. Decidir si `ITextCleaner` permanece temporalmente como API heredada.
2. Evitar romper consumidores sin motivo.
3. Encapsular la API antigua como adaptador del motor nuevo cuando éste exista.
4. Marcar obsolescencia sólo cuando exista sustituto funcional y guía de migración.
5. No mantener dos implementaciones divergentes de limpieza.

**Cierre:** API antigua compatible o migración documentada y pruebas de regresión.

---

## BLOQUE B — Modelo intermedio y motor

### Paso 08 — Documento raíz y metadatos del IR

**Objetivo:** crear el contenedor semántico común.

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Documents/Document.cs`
- `src/MarkupToPlain.Core/Documents/DocumentMetadata.cs`
- `src/MarkupToPlain.Core/Documents/DocumentNode.cs`
- `src/MarkupToPlain.Core/Documents/DocumentAttribute.cs`
- `src/MarkupToPlain.Core/Documents/ResourceReference.cs`
- pruebas `tests/MarkupToPlain.Core.Tests/Documents/`.

**Archivos modificados:** contratos de lectura para devolver `Document`.

**Tareas:** definir orden, identidad, metadatos, atributos, referencias, inmutabilidad y límites.

**Cierre:** modelo validado, sin referencias a etiquetas específicas de un parser.

### Paso 09 — Nodos de bloque

**Objetivo:** modelar estructura documental de bloque.

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Documents/Blocks/SectionNode.cs`
- `HeadingNode.cs`
- `ParagraphNode.cs`
- `BlockQuoteNode.cs`
- `CodeBlockNode.cs`
- `ThematicBreakNode.cs`
- `ListNode.cs`
- `ListItemNode.cs`
- pruebas correspondientes.

**Tareas:** anidamiento, niveles de título, listas ordenadas/no ordenadas, numeración, bloques de código y orden documental.

**Cierre:** invariantes y límites de profundidad probados.

### Paso 10 — Nodos inline y elementos complejos

**Objetivo:** representar contenido inline sin concatenarlo prematuramente.

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Documents/Inline/TextRunNode.cs`
- `EmphasisNode.cs`
- `StrongNode.cs`
- `CodeSpanNode.cs`
- `LinkNode.cs`
- `ImageNode.cs`
- `InlineMathNode.cs`
- `src/MarkupToPlain.Core/Documents/Blocks/TableNode.cs`
- `TableRowNode.cs`
- `TableCellNode.cs`
- `FootnoteNode.cs`
- `EndnoteNode.cs`
- `UnknownNode.cs`
- pruebas específicas.

**Tareas:** conservar destinos, texto alternativo, celdas, encabezados, notas y contenido desconocido de forma segura.

**Cierre:** árbol completo con pruebas de orden y anidamiento.

### Paso 11 — Escritor de texto plano

**Objetivo:** que TXT sea una salida del IR y no un conjunto de limpiadores por extensión.

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Text/PlainTextWriter.cs`
- `src/MarkupToPlain.Core/Text/PlainTextWriterOptions.cs`
- `src/MarkupToPlain.Core/Text/PlainTextProfile.cs`
- pruebas golden en `tests/MarkupToPlain.Core.Tests/Text/Fixtures/`.

**Archivos modificados:** `ITextCleaner`/adaptador para delegar en el escritor.

**Tareas:** implementar `readable`, `accessible`, `compact`, `verbatim`; listas, tablas, enlaces, imágenes, títulos, código, notas y saltos; salida determinista.

**Cierre:** golden tests, Unicode y perfiles documentados.

### Paso 12 — Registro de formatos y detección

**Objetivo:** descubrir lectores/escritores disponibles y determinar el formato real.

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Formats/FormatRegistry.cs`
- `src/MarkupToPlain.Core/Formats/FormatDetectionResult.cs`
- pruebas de registro y detección.

**Tareas:** combinar extensión, MIME, firma, inspección inicial y selección explícita; informar discrepancias; no aceptar silenciosamente formato desconocido.

**Cierre:** detección determinista y diagnósticos de ambigüedad.

### Paso 13 — Planificador y motor de conversión

**Objetivo:** orquestar detección, lectura, IR, escritura y validación.

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Conversion/ConversionPlanner.cs`
- `src/MarkupToPlain.Core/Conversion/DocumentConversionEngine.cs`
- `src/MarkupToPlain.Core/Conversion/ConversionPlan.cs`
- `src/MarkupToPlain.Core/Conversion/ConversionPath.cs`
- pruebas unitarias e integración de Core.

**Tareas:**
1. Resolver lector y escritor disponibles.
2. Elegir ruta directa o mediante IR.
3. Estimar pérdida antes de escribir.
4. Aplicar política de pérdida.
5. Respetar cancelación y límites.
6. Devolver resultado y diagnósticos.
7. Evitar dependencias circulares y estado mutable compartido.

**Cierre:** flujo de conversión end-to-end con lectores/escritores de prueba.

---

## BLOQUE C — Parsers y formatos textuales P0/P1

### Paso 14 — Crear proyecto MarkupToPlain.Formats

**Objetivo:** aislar parsers y serializers de Core.

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/MarkupToPlain.Formats.csproj`
- `tests/MarkupToPlain.Formats.Tests/MarkupToPlain.Formats.Tests.csproj`
- registro inicial de servicios y README del proyecto.
- referencias de ambos proyectos en `MarkupToPlain.slnx`.

**Archivos modificados:** `Directory.Packages.props` y configuración común para paquetes que se hayan seleccionado.

**Tareas:** evaluar licencia, mantenimiento, compatibilidad net11.0 y superficie de ataque antes de elegir paquetes. No incorporar paquetes para formatos que no se implementen en el mismo bloque.

**Cierre:** proyectos compilan y los tests ejecutan.

### Paso 15 — HTML5 y XHTML

**Objetivo:** parsing HTML5 tolerante y extracción semántica.

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/Html/HtmlFormatReader.cs`
- `HtmlFormatWriter.cs`
- `HtmlFormatDescriptor.cs`
- `HtmlConversionOptions.cs` (sólo si las opciones son específicas)
- pruebas `tests/MarkupToPlain.Formats.Tests/Html/` y fixtures.

**Tareas:** DOM, títulos, párrafos, listas, tablas, enlaces, imágenes, texto alternativo, bloques de código, saltos y contenido oculto; scripts/style/noscript según política; no cargar recursos externos.

**Cierre:** fixtures válidos/malformados, HTML5 y XHTML declarados separadamente cuando corresponda.

### Paso 16 — XML genérico seguro

**Objetivo:** preservar namespaces, atributos, nodos y texto mixto.

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/Xml/XmlFormatReader.cs`
- `XmlFormatWriter.cs`
- `XmlFormatValidator.cs`
- `XmlFormatDescriptor.cs`
- pruebas `tests/MarkupToPlain.Formats.Tests/Xml/`.

**Tareas:** `XmlReaderSettings` seguros, DTD prohibido, resolución externa deshabilitada, namespaces, atributos, comentarios/instrucciones según opciones, límites y conversión a IR/RawMarkup.

**Cierre:** pruebas de entidades, namespaces, XML malformado y round-trip.

### Paso 17 — JSON y JSON Lines

**Objetivo:** parsing y escritura estructurados completos.

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/Json/JsonFormatReader.cs`
- `JsonFormatWriter.cs`
- `JsonLinesFormatReader.cs`
- `JsonLinesFormatWriter.cs`
- `JsonFormatDescriptor.cs`
- pruebas `tests/MarkupToPlain.Formats.Tests/Json/`.

**Tareas:** objetos, arrays, strings, números, booleanos, null, secuencias NDJSON, profundidad, UTF y opciones de indentación/orden cuando proceda.

**Cierre:** fixtures válidos/invalidos, round-trip y límites.

### Paso 18 — YAML 1.2

**Objetivo:** parsing YAML real y seguro.

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/Yaml/YamlFormatReader.cs`
- `YamlFormatWriter.cs`
- `YamlFormatDescriptor.cs`
- pruebas `tests/MarkupToPlain.Formats.Tests/Yaml/`.

**Tareas:** evaluar parser mantenido; documentos múltiples, tipos, bloques, anchors/aliases; límites anti-expansión; mapear sólo los tipos representables y registrar pérdida.

**Cierre:** fixtures YAML 1.2 y pruebas de alias expansivos, profundidad y round-trip.

### Paso 19 — CSV y TSV

**Objetivo:** procesar tablas delimitadas correctamente.

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/DelimitedText/DelimitedTextReader.cs`
- `DelimitedTextWriter.cs`
- `DelimitedTextOptions.cs`
- descriptores CSV y TSV
- pruebas `tests/MarkupToPlain.Formats.Tests/DelimitedText/`.

**Tareas:** delimitadores configurables, comillas, escapes, CRLF/LF, registros multilínea, BOM, encabezados, valores vacíos y límites.

**Cierre:** fixtures RFC 4180 y dialectos documentados.

### Paso 20 — TOML, INI y Java Properties

**Objetivo:** ampliar formatos de configuración estructurados.

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/Toml/TomlFormatReader.cs`
- `TomlFormatWriter.cs`
- `src/MarkupToPlain.Formats/Ini/IniFormatReader.cs`
- `IniFormatWriter.cs`
- `src/MarkupToPlain.Formats/Properties/PropertiesFormatReader.cs`
- `PropertiesFormatWriter.cs`
- pruebas por familia.

**Tareas:** respetar tipos, secciones, claves repetidas, escapes y comentarios según el estándar/variante; declarar claramente las limitaciones.

**Cierre:** corpus por formato y conversiones probadas.

### Paso 21 — SVG y MathML

**Objetivo:** tratar vocabularios XML especializados.

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/Svg/SvgFormatReader.cs`
- `SvgFormatWriter.cs` si se justifica.
- `src/MarkupToPlain.Formats/MathMl/MathMlFormatReader.cs`
- escritores sólo si se define una salida fiable.
- pruebas por familia.

**Tareas:** SVG como documento gráfico con títulos/descripciones/texto y referencias; MathML como estructura matemática, sin convertir fórmulas complejas a texto plano de forma engañosa.

**Cierre:** alcance y pérdidas documentados.

### Paso 22 — Markdown CommonMark y GFM

**Objetivo:** reemplazar las regex actuales por parser real.

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/Markdown/MarkdownFormatReader.cs`
- `MarkdownFormatWriter.cs`
- `MarkdownFormatOptions.cs`
- `MarkdownFormatDescriptor.cs`
- pruebas `tests/MarkupToPlain.Formats.Tests/Markdown/`.

**Tareas:** CommonMark; GFM como perfil separado; tablas, task lists, autolinks, footnotes si el parser elegido lo soporta; preservar fences y bloques; no ejecutar MDX.

**Cierre:** corpus de conformidad, fixtures anidados y round-trip.

### Paso 23 — RTF

**Objetivo:** sustituir la limpieza aproximada por lectura correcta de RTF.

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/Rtf/RtfFormatReader.cs`
- `RtfFormatDescriptor.cs`
- writer sólo si se prueba una serialización adecuada.
- pruebas `tests/MarkupToPlain.Formats.Tests/Rtf/`.

**Tareas:** grupos, destinos, control words, Unicode, escapes hex, tablas y párrafos; no eliminar controles mediante regex general.

**Cierre:** corpus con RTF generado por varias aplicaciones.

---

## BLOQUE D — Otros lenguajes de marcado y conversión cruzada

### Paso 24 — AsciiDoc y reStructuredText

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/AsciiDoc/AsciiDocFormatReader.cs`
- `AsciiDocFormatWriter.cs` si el alcance lo permite.
- `src/MarkupToPlain.Formats/ReStructuredText/ReStructuredTextFormatReader.cs`
- writer si se valida.
- pruebas y fixtures de ambas familias.

**Objetivo:** soporte semántico de los subconjuntos declarados, sin ejecutar extensiones ni inclusiones externas.

### Paso 25 — Org mode, Textile, MediaWiki y BBCode

**Archivos nuevos:**
- lectores/escritores en carpetas `Org/`, `Textile/`, `MediaWiki/`, `BBCode/`.
- descriptores y opciones específicos sólo donde sean necesarios.
- proyectos de pruebas gemelos si estas familias se separan como proyectos productivos.

**Objetivo:** implementar por familias y declarar subconjuntos, no usar un parser universal ficticio.

### Paso 26 — DocBook, DITA, JATS, TEI y OPML

**Archivos nuevos:**
- adaptadores por vocabulario bajo `src/MarkupToPlain.Formats/Xml/Vocabularies/`.
- pruebas/fixtures por vocabulario.

**Objetivo:** reutilizar el lector XML seguro y añadir perfiles semánticos; no duplicar parsing XML básico.

### Paso 27 — LaTeX, Typst, MDX, SRT y WebVTT

**Archivos nuevos:**
- carpetas y adaptadores por formato bajo `src/MarkupToPlain.Formats/`.
- descriptores y tests correspondientes.

**Objetivo:** subconjuntos explícitos; conservar comandos/desconocidos como opacos cuando sea seguro; preservar marcas temporales y segmentos de subtítulos. MDX/JSX nunca se ejecuta.

### Paso 28 — Writers y conversión entre formatos P0/P1

**Objetivo:** habilitar rutas entre formatos, no sólo extracción a TXT.

**Archivos nuevos:**
- writers que falten para HTML, XML, JSON, YAML, TOML, CSV/TSV, Markdown/GFM, AsciiDoc, reST y RTF.
- `src/MarkupToPlain.Formats/Conversion/FormatConversionRegistration.cs` si se necesita registro agrupado.
- pruebas `tests/MarkupToPlain.Formats.Tests/Conversion/`.

**Rutas mínimas:**
- XML → HTML.
- HTML → JSON estructurado.
- HTML ↔ Markdown.
- Markdown → TXT y HTML → TXT.
- YAML ↔ JSON.
- TOML ↔ JSON.
- CSV/TSV ↔ JSON.
- XML ↔ JSON mediante reglas explícitas de atributos, namespaces, texto mixto, arrays y tipos.

**Tareas:** perfilar pérdida, validar salidas, escapar correctamente, mantener namespaces y no inventar semántica.

**Cierre:** matriz de rutas automatizada, round-trip semántico donde corresponda y advertencias en las rutas con pérdida.

---

## BLOQUE E — Documentos empaquetados

### Paso 29 — Infraestructura segura de paquetes ZIP

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/Packages/SafePackageReader.cs`
- `PackageReadOptions.cs`
- `PackageEntryDescriptor.cs`
- pruebas `tests/MarkupToPlain.Formats.Tests/Packages/`.

**Objetivo:** acceso seguro a ZIP sin extracción indiscriminada.

**Tareas:** límites de entradas, bytes comprimidos/descomprimidos, ratio, rutas, duplicados, Zip Slip, cancelación y XML seguro.

### Paso 30 — OpenDocument Text (ODT/OTT)

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/OpenDocument/Text/OpenDocumentTextReader.cs`
- `OpenDocumentTextWriter.cs` sólo si se aborda escritura en este paso.
- descriptor y opciones.
- pruebas `tests/MarkupToPlain.Formats.Tests/OpenDocument/Text/` y fixtures.

**Tareas:** ODF 1.4 como objetivo, compatibilidad documentada con 1.2/1.3; estilos, encabezados, pies, listas, tablas, notas, enlaces, imágenes y metadatos.

### Paso 31 — OpenDocument Spreadsheet (ODS/OTS)

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/OpenDocument/Spreadsheet/OpenDocumentSpreadsheetReader.cs`
- writer si se valida.
- descriptor y opciones.
- pruebas y fixtures.

**Tareas:** hojas, orden, celdas, tipos, valores, fórmulas como texto, rangos repetidos, celdas combinadas, nombres definidos y selección de hojas/rangos.

### Paso 32 — OpenDocument Presentation (ODP/OTP)

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/OpenDocument/Presentation/OpenDocumentPresentationReader.cs`
- writer si se valida.
- descriptor y opciones.
- pruebas y fixtures.

**Tareas:** diapositivas, orden, títulos, cuadros de texto, listas, notas, texto alternativo y tablas.

### Paso 33 — ODG/OTG y EPUB 2/3

**Archivos nuevos:**
- adaptadores ODG/OTG en `OpenDocument/Drawing/`.
- `src/MarkupToPlain.Formats/Epub/EpubReader.cs`
- descriptor, opciones y pruebas correspondientes.

**Tareas:** ODG con cobertura parcial explícita; EPUB OPF, navegación, spine, XHTML, CSS, recursos y orden de lectura; no scripts ni recursos remotos.

### Paso 34 — OOXML DOCX/XLSX/PPTX

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/Ooxml/Word/OoxmlWordReader.cs`
- `src/MarkupToPlain.Formats/Ooxml/Spreadsheet/OoxmlSpreadsheetReader.cs`
- `src/MarkupToPlain.Formats/Ooxml/Presentation/OoxmlPresentationReader.cs`
- descriptores, opciones y tests por familia.

**Tareas:** lectura estructural, texto, tablas, listas, notas y relaciones relevantes; fórmulas como expresión, sin ejecución; macros y contenido activo nunca se ejecutan. Escritura sólo tras pruebas de interoperabilidad suficientes.

### Paso 35 — PDF como adaptador documental

**Archivos nuevos:**
- `src/MarkupToPlain.Formats/Pdf/PdfDocumentReader.cs`
- descriptor y opciones.
- pruebas y fixtures.

**Tareas:** extracción de texto seleccionable, orden y páginas; distinguir PDF textual de escaneado; OCR queda opcional y separado. No confundir PDF con lenguaje de marcado.

---

## BLOQUE F — Google Workspace

### Paso 36 — Proyecto opcional GoogleWorkspace

**Archivos nuevos:**
- `src/MarkupToPlain.GoogleWorkspace/MarkupToPlain.GoogleWorkspace.csproj`
- `tests/MarkupToPlain.GoogleWorkspace.Tests/MarkupToPlain.GoogleWorkspace.Tests.csproj`
- referencias a la solución.
- README y documentación de configuración.

**Tareas:** aislar Google SDK y dependencias; el Core y los formatos locales deben seguir funcionando sin este proyecto.

### Paso 37 — OAuth, credenciales y almacén seguro

**Archivos nuevos:**
- `src/MarkupToPlain.GoogleWorkspace/Authentication/GoogleAuthorizationService.cs`
- `GoogleCredentialStore.cs`
- `GoogleOAuthOptions.cs`
- `GoogleAuthenticationResult.cs`
- pruebas con mocks.

**Tareas:** OAuth 2.0 de usuario; scopes mínimos; consentimiento y revocación; almacén seguro del sistema operativo; nunca tokens en logs, argumentos o repositorio.

### Paso 38 — Drive: búsqueda, descarga y exportación

**Archivos nuevos:**
- `src/MarkupToPlain.GoogleWorkspace/Drive/GoogleDriveClient.cs`
- `GoogleDriveFile.cs`
- `GoogleExportService.cs`
- `GoogleExportFormats.cs`
- `GoogleWorkspaceFormatMapper.cs`
- pruebas HTTP simuladas.

**Tareas:** MIME `application/vnd.google-apps.*`; búsqueda/listado paginado; binarios con `files.get` + `alt=media`; nativos Workspace con `files.export`; consultar `about.exportFormats`; errores y cuotas; límite documentado de exportación; cancelación y reintentos sólo transitorios.

### Paso 39 — Integración de Google con el motor

**Archivos nuevos:**
- `src/MarkupToPlain.GoogleWorkspace/Conversion/GoogleDocumentConversionService.cs`
- pruebas de integración.

**Tareas:** exportar a un formato local compatible y entregar el stream al motor existente. Importación a Google será una capacidad posterior, separada y con confirmación explícita.

---

## BLOQUE G — CLI y automatización

### Paso 40 — Auditoría y pruebas gemelas de CLI

**Archivos a inspeccionar:**
- todos los archivos actuales de `MarkupToPlain.CLI`
- recursos `.resx`
- `MarkupToPlain.CLI.csproj`
- `Program.cs`, `UiText.cs` y clases de argumentos existentes.

**Archivos nuevos:**
- `tests/MarkupToPlain.CLI.Tests/MarkupToPlain.CLI.Tests.csproj`
- pruebas de argumentos, presentación y ejecución.

**Objetivo:** preservar lo que ya funciona y retirar lógica de conversión de la CLI.

### Paso 41 — Comandos convert, clean, inspect, validate y formats

**Archivos nuevos/modificados:**
- `src/MarkupToPlain.CLI/Commands/ConvertCommand.cs`
- `CleanCommand.cs`
- `InspectCommand.cs`
- `ValidateCommand.cs`
- `FormatsCommand.cs`
- parser/dispatcher de comandos.
- recursos `.resx` es-ES/en-GB.
- pruebas CLI correspondientes.

**Tareas:** `--from`, `--to`, `--output`, `--profile`, `--loss-policy`, `--format-options`, `--encoding`, diagnósticos text/JSON, códigos de salida estables.

### Paso 42 — Archivos, directorios y flujos

**Archivos nuevos/modificados:**
- `src/MarkupToPlain.CLI/IO/InputResolver.cs`
- `OutputResolver.cs`
- `DirectoryBatchProcessor.cs`
- pruebas E2E de rutas y streams.

**Tareas:** stdin/stdout, directorios recursivos, include/exclude, colisiones, overwrite explícito, dry-run, fallback documentado, temporales atómicos y cancelación.

### Paso 43 — Manifiestos batch y comandos Google

**Archivos nuevos:**
- `src/MarkupToPlain.CLI/Batch/BatchManifest.cs`
- `BatchManifestReader.cs`
- `BatchCommand.cs`
- `src/MarkupToPlain.CLI/Commands/GoogleAuthCommand.cs`
- pruebas de manifiestos y comandos.

**Tareas:** JSON versionado, validar antes de ejecutar, paralelismo limitado, recuperación parcial y `auth google login/status/logout`. `--silent` nunca solicita entrada.

---

## BLOQUE H — Transformaciones, robustez y publicación

### Paso 44 — Motor de transformaciones tipadas

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Transformations/ITransformation.cs`
- `TransformationPipeline.cs`
- `TransformationContext.cs`
- tipos de operaciones tipadas.
- tests gemelos.

**Objetivo:** selección, eliminación, renombrado, mapeo, filtrado, normalización, envoltura y extracción sobre el IR, sin ejecutar código arbitrario.

### Paso 45 — Reglas JSON/YAML y perfiles reutilizables

**Archivos nuevos:**
- `src/MarkupToPlain.Core/Transformations/TransformationProfile.cs`
- `TransformationProfileValidator.cs`
- esquemas versionados bajo `docs/schemas/` o carpeta de recursos.
- tests de validación y seguridad.

**Tareas:** variables/expresiones limitadas, plantillas seguras, perfiles por proyecto y diagnósticos de cambios.

### Paso 46 — Streaming, paralelismo y rendimiento

**Archivos nuevos:**
- adaptadores de streaming donde se justifique.
- `benchmarks/MarkupToPlain.Benchmarks/MarkupToPlain.Benchmarks.csproj`
- benchmarks por formato y tamaño.
- tests de carga/cancelación.

**Tareas:** streaming CSV, JSON Lines, XML y texto cuando proceda; paralelismo limitado, backpressure, límites y optimización guiada por medidas.

### Paso 47 — Seguridad avanzada, conformidad y fuzzing

**Archivos nuevos:**
- corpus de fixtures válidos/malformados por formato.
- proyectos/configuración de fuzzing cuando sean viables.
- `docs/security/threat-model.md`
- `docs/formats/` fichas por formato.
- SBOM y configuración de análisis de dependencias en CI.

**Tareas:** fuzzing, differential testing, pruebas ZIP/XML/YAML/HTML, revisión de licencias, regresión y vulnerabilidades.

### Paso 48 — Documentación técnica y de usuario

**Archivos nuevos/modificados:**
- `README.md`, `README.es-ES.md`, `README.en-GB.md` según estrategia acordada.
- README por proyecto.
- `docs/installation.md`
- `docs/cli.md`
- `docs/api.md`
- `docs/formats/format-support.md`
- `docs/conversion/loss-matrix.md`
- `docs/google-workspace.md`
- `docs/security.md`
- `docs/architecture/` y ADRs.
- `CHANGELOG.md`
- `CONTRIBUTING.md`

**Tareas:** mantener documentación bilingüe es-ES/en-GB; separar capacidades reales de objetivos futuros.

### Paso 49 — CI, empaquetado y release

**Archivos nuevos/modificados:**
- workflows bajo `.github/workflows/`.
- `.config/dotnet-tools.json` si se usan herramientas locales.
- `Directory.Build.props` y proyectos para SourceLink/símbolos si procede.
- metadatos de paquetes en cada `.csproj`.
- scripts reproducibles de release.

**Tareas:** CI Windows/Linux; restore/build/test/format/analyzers/pack; NuGet Core y Formats; GoogleWorkspace opcional; SemVer, SBOM, firma, símbolos, SourceLink y notas de versión.

**Cierre final:** instalación limpia, paquetes verificados, matriz de formatos publicada, documentación coherente, pruebas reproducibles y ninguna afirmación de soporte que no esté demostrada.

---

## 6. Matriz de formatos y prioridad de ejecución

El desarrollo seguirá estas familias, sin prometer soporte completo hasta pasar pruebas:

| Familia | Formatos | Prioridad |
|---|---|---:|
| Web y marcado base | HTML5, XHTML, XML, SVG | P0 |
| Datos | JSON, JSONL/NDJSON, YAML 1.2, CSV, TSV | P0 |
| Marcado documental | CommonMark, GFM | P0 |
| Configuración | TOML, INI, Java Properties | P1 |
| Texto/documentación | RTF, AsciiDoc, reStructuredText | P1 |
| Marcado extendido | Org, Textile, MediaWiki, BBCode | P2 |
| XML especializado | MathML, DocBook, DITA, JATS, TEI, OPML | P2/P3 |
| Otros | JSON5/JSONC, LaTeX, Typst, MDX, SRT, WebVTT | P2/P3 |
| OpenDocument | ODT/OTT, ODS/OTS, ODP/OTP, ODG/OTG | P1/P3 |
| Libros | EPUB 2/3 | P1 |
| Office | DOCX, XLSX, PPTX | P1 |
| Google | Docs, Sheets, Slides, Drawings | P1/P2 |
| Documentos | PDF textual; OCR opcional separado | P2 |

### Rutas de conversión prioritarias

- XML → HTML.
- HTML → JSON estructurado.
- HTML ↔ Markdown.
- Markdown → TXT y HTML → TXT.
- YAML ↔ JSON.
- TOML ↔ JSON.
- CSV/TSV ↔ JSON.
- XML ↔ JSON con reglas declaradas para atributos, namespaces, texto mixto, arrays y tipos.
- ODT → HTML/Markdown/TXT/JSON.
- ODS → CSV/TSV/JSON/HTML/TXT.
- ODP → HTML/Markdown/TXT/JSON.
- Google Docs/Sheets/Slides → exportaciones admitidas.
- EPUB → HTML/Markdown/TXT.

---

## 7. Decisiones que no deben suponerse

Cuando un paso necesite una decisión no resuelta, detenerse y plantear sólo la pregunta imprescindible. En particular:

- versión exacta del SDK .NET 11 y política de actualización;
- nombre final del ejecutable CLI;
- ubicación definitiva `src/` o estructura actual;
- paquetes concretos de parsing y licencias;
- codificación por defecto;
- convención XML → JSON;
- forma de HTML → JSON: DOM o extracción semántica;
- conservación de comentarios, metadatos y recursos;
- perfiles de CSS/contenido oculto;
- OAuth desktop/loopback y almacén seguro por plataforma;
- importación Google o sólo exportación en la primera versión;
- escritura de ODF/OOXML y alcance de round-trip.

Si la decisión ya está explícitamente fijada en el código o por el usuario, no volver a preguntarla.

---

## 8. Criterios globales de finalización

El producto sólo se considerará completo cuando:

1. La solución y todos sus proyectos compilen en SDK/plataformas declarados.
2. Cada proyecto de producción tenga pruebas específicas.
3. Los tests unitarios, integración, E2E y seguridad aplicables pasen.
4. Cada formato tenga estándar/versión, capacidades y subconjunto documentados.
5. Las rutas de conversión declaradas estén probadas.
6. Las pérdidas se detecten y comuniquen según la política.
7. No se ejecuten contenidos activos de documentos.
8. Los límites de tamaño, profundidad, tiempo y memoria estén definidos.
9. Google Workspace sea opcional y seguro.
10. NuGet packages se generen e inspeccionen correctamente.
11. READMEs, API docs, CLI docs, matriz de formatos y changelog estén actualizados.
12. La solución final se entregue en ZIP con código, pruebas, documentación, recursos y configuración, excluyendo secretos, credenciales, `bin/`, `obj/` y artefactos temporales innecesarios.

---

## 9. Estado y registro de progreso

Actualizar esta tabla al cerrar cada paso. No marcar un paso como terminado si sólo se ha redactado código sin validar.

| Paso | Estado | Evidencia/observaciones |
|---:|---|---|
| 00 | Pendiente | Inventario completo de la solución real |
| 01 | Pendiente | Configuración estática y reproducible |
| 02 | Pendiente | NuGet Core y tests gemelos |
| 03–07 | Pendiente | Contratos y compatibilidad Core |
| 08–13 | Pendiente | IR y motor |
| 14–28 | Pendiente | Formatos textuales y conversión |
| 29–35 | Pendiente | Paquetes y documentos |
| 36–39 | Pendiente | Google Workspace |
| 40–43 | Pendiente | CLI y automatización |
| 44–49 | Pendiente | Transformaciones, seguridad, docs y release |

**Estado inicial de este documento:** los pasos no se consideran completados por el mero hecho de que existan prototipos previos. El Paso 00 es el primer paso que debe ejecutarse con el árbol completo del repositorio.
