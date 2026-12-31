---
title: MarkupToPlain
subtitle: Manual de usuario · versión 0.0.1
lang: es-ES
---

# Qué hace

MarkupToPlain saca el texto de tus documentos y los convierte de un formato a otro: Markdown, HTML, Word, EPUB, PDF, CSV y muchos más. Se usa desde la consola, en Windows y en Linux. Nunca cambia el documento original.

# Instalar

Necesitas [Git](https://git-scm.com/downloads) y el [SDK de .NET 11](https://dotnet.microsoft.com/download/dotnet/11.0). Abre una consola y escribe:

```
git clone https://github.com/croketworld/MarkupToPlain.git
cd MarkupToPlain
dotnet publish MarkupToPlain.CLI --configuration Release --output publicado
```

El programa queda en la carpeta `publicado`. Entra en ella con `cd publicado`. En los ejemplos de este manual, escribe `.\MarkupToPlain` en Windows o `./MarkupToPlain` en Linux.

Para comprobarlo, pide la ayuda: `MarkupToPlain --help`.

# Sacar el texto

![Consola con un documento limpiado, convertido e inspeccionado](../images/consola-es.png)

| Quiero… | Escribo… |
| --- | --- |
| El texto de un documento | `MarkupToPlain clean informe.docx` |
| Verlo en pantalla, sin guardarlo | `MarkupToPlain clean informe.docx --output -` |
| Elegir dónde se guarda | `MarkupToPlain clean informe.docx --output texto.txt` |
| El texto de toda una carpeta | `MarkupToPlain clean documentos --output texto` |
| Solo algunos archivos | `MarkupToPlain clean documentos --output texto --include "*.md"` |
| Ver qué haría, sin escribir nada | Añado `--dry-run` |

Si no dices dónde, el texto se guarda junto al documento, con el mismo nombre y la extensión `.txt`.

## Cómo queda el texto

Añade `--profile` y uno de estos nombres:

| Perfil | Para qué sirve |
| --- | --- |
| `readable` | Leerlo con comodidad. Es el que se usa si no eliges otro |
| `accessible` | Lectores de pantalla: marca los títulos, por ejemplo `[H1] Informe` |
| `compact` | Ocupar poco, para buscar o indexar |
| `verbatim` | Conservar al máximo el texto y sus saltos de línea |

# Convertir a otro formato

Pasar un documento a HTML:

```text
MarkupToPlain convert informe.md --to html --output informe.html
```

Cambiar el separador de un CSV:

```text
MarkupToPlain convert datos.csv --to csv --format-options "output-delimiter=tab" --output -
```

Convertir solo una hoja de un libro:

```text
MarkupToPlain convert libro.xlsx --to csv --format-options "sheet=Resumen" --output hoja.csv
```

Saber qué formatos hay:

```text
MarkupToPlain formats
```

En la lista de formatos, `Read` significa que lo lee, `Write` que lo escribe y `Partial` que admite solo una parte.

Algunos formatos no pueden guardar todo. Un CSV, por ejemplo, solo guarda la primera tabla. Con `--loss-policy fail`, el programa no convierte si se va a perder algo. Sin esa opción, avisa de lo que se queda fuera.

# Revisar un documento

| Quiero… | Escribo… |
| --- | --- |
| Saber su formato y su tamaño | `MarkupToPlain inspect informe.md` |
| Comprobar si es válido | `MarkupToPlain validate datos.xml` |

# Hacer varias conversiones de una vez

Escribe la lista en un archivo, por ejemplo `lista.json`:

```
{
  "version": "1.0",
  "items": [
    { "input": "informe.md", "to": "html", "output": "informe.html" },
    { "input": "datos.csv", "to": "json", "output": "datos.json" }
  ]
}
```

Después escribe `MarkupToPlain batch lista.json`.

# Si algo no va bien

| Qué pasa | Qué puedes hacer |
| --- | --- |
| «Colisión de salida» | El archivo ya existe. Elige otro nombre o añade `--overwrite` para reemplazarlo. |
| «Entrada no encontrada» | Revisa el nombre y la carpeta. Si tiene espacios, ponlo entre comillas. |
| «No hay ningún escritor registrado» | Ese formato no se puede escribir. Mira `MarkupToPlain formats`. |
| «La conversión fue rechazada» | Se iba a perder contenido. Quita `--loss-policy fail` si lo aceptas. |
| Un PDF sale sin texto | Está escaneado: contiene imágenes, no texto. |
| Los mensajes salen en otro idioma | Añade `--lang es-ES`. |
| Es otra cosa | Cuéntalo en [GitHub](https://github.com/croketworld/MarkupToPlain/issues). |

Para usarlo en un script: termina con 0 si todo va bien, con 1 si no puede leer o escribir, con 2 si el documento no es válido o se perdería contenido, y con 64 si la orden está mal escrita.

# Desinstalar

Borra la carpeta `MarkupToPlain`. No instala nada fuera de ella.
