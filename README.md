# CompilerStudio

A WPF-based interactive compiler front-end for a custom teaching language, built as a final project for the Compiler Principles course at Nanjing Tech University.

![Platform](https://img.shields.io/badge/platform-Windows-blue)
![Framework](https://img.shields.io/badge/.NET-8.0-purple)
![Language](https://img.shields.io/badge/language-C%23-green)
![UI](https://img.shields.io/badge/UI-WPF-orange)

---

## What It Does

CompilerStudio compiles a simple imperative language through all classical front-end phases and displays every intermediate artifact live in the IDE:

| Phase | Output |
|-------|--------|
| Lexical Analysis | Token stream (type + lexeme + position) |
| Syntax Analysis | LL(1) recursive-descent parse log |
| Semantic Analysis | Symbol table with type checking |
| Intermediate Code | Quadruple (four-tuple) IR with backpatching |

---

## Language Features

The custom language uses `$dollar-delimited$` identifiers (a deliberate design choice to make the lexer state machine unambiguous).

```
int $x$, $y$, $max$;
$x$ = 10;
$y$ = 20;
if ($x$ > $y$) then
  $max$ = $x$;
else
  $max$ = $y$;
```

Supported constructs:
- **Types**: `int`, `real`
- **Declarations**: `int $a$, $b$;`
- **Assignment**: `$x$ = <expr>;`
- **Arithmetic**: `+`, `-`, `*` with proper precedence
- **Relational**: `>`, `<`, `>=`, `<=`, `==`, `!=`
- **If / If-Else** with optional `begin...end` blocks
- **While** loops: `while (<cond>) do begin ... end;`
- **Compound statements**: `begin ... end`
- **Line comments**: `// ...`

---

## Architecture

```
Source Text
    │
    ▼
┌─────────────┐
│   Lexer     │  37-state DFA, 18 token types
│  NextInput()│  Demand-driven (called by parser)
└──────┬──────┘
       │ token stream
       ▼
┌─────────────┐
│   Parser    │  LL(1) recursive-descent
│  ParseXxx() │  Left-recursion eliminated
└──────┬──────┘
       │ AST traversal
       ▼
┌─────────────┐
│  Translator │  Quadruple IR generation
│TranslateXxx │  Backpatching for control flow
└──────┬──────┘
       │ quad table
       ▼
┌─────────────┐
│  CompilerUI │  WPF + AvalonEdit
│             │  Live artifact panels
└─────────────┘
```

### Key Implementation Details

**37-State DFA Lexer** — `NextInput()` implements a hand-coded DFA that recognizes:
- Dollar-delimited identifiers: `$[a-z][a-z0-9]*$`
- Integer and real literals
- All operators and separators
- Reserved keywords via table lookup after identifier recognition

**LL(1) Parser with Left-Recursion Elimination** — Arithmetic expressions use the standard transformation:
```
<E>  → <T> <E'>
<E'> → + <T> <E'> | - <T> <E'> | ε
<T>  → <F> <T'>
<T'> → * <F> <T'> | / <F> <T'> | ε
```

**Backpatching** — Control-flow jumps are emitted as `(j, -, -, 0)` placeholders; the target address is filled in by `UpdateResult(index, address)` after the branch body is fully parsed.

**Symbol Table** (`CompIdTable`) — Stores identifiers with type, scope depth, and the quad index where they were declared.

---

## UI Layout

```
┌─────────────────────────────────────────────────────────────────┐
│  Explorer (200px)  │  AvalonEdit Source  │  Artifacts (360px)  │
│  - File tree       │  Syntax highlighted │  ┌─────┬──────┬───┐ │
│  - Recent files    │  Custom language    │  │Parse│Quads │Tok│ │
│                    │                     │  ├─────┼──────┼───┤ │
│                    │                     │  │Sym. │Summ. │Err│ │
├────────────────────┴─────────────────────┴──┴─────┴──────┴───┘ │
│  PANELS (180px): Session Log │ Recent Files │ Session History   │
└─────────────────────────────────────────────────────────────────┘
```

Powered by [AvalonEdit](https://github.com/icsharpcode/AvalonEdit) with a custom `.xshd` syntax definition.

---

## Building from Source

**Prerequisites**
- Windows 10/11
- .NET 8 SDK
- Visual Studio 2022 or `dotnet` CLI

```bash
git clone https://github.com/<your-username>/compiler-studio.git
cd compiler-studio
dotnet restore
dotnet build
dotnet run
```

---

## Example Programs

The `examples/` folder contains ready-to-load programs:

| File | Demonstrates |
|------|-------------|
| `01_simple_assignment.txt` | Declarations, arithmetic assignment |
| `02_if_else.txt` | Conditional with single statements |
| `03_while_loop.txt` | Loop with compound body |
| `04_nested_compound.txt` | Nested if-else with begin...end blocks |
| `05_subtraction.txt` | Subtraction operator |
| `06_mixed_arithmetic.txt` | Mixed `+`, `-`, `*` with precedence |
| `07_countdown.txt` | While loop counting down with `-` |

See [LANGUAGE.md](LANGUAGE.md) for the full grammar, operator table, and IR reference.

---

## Sample Quadruple Output

For `if ($x$ > $y$) then $max$ = $x$; else $max$ = $y$;`:

| # | Op | Arg1 | Arg2 | Result |
|---|-----|------|------|--------|
| 0 | j>  | x    | y    | 3      |
| 1 | j   | -    | -    | 4      |
| 2 | =   | y    | -    | max    |
| 3 | =   | x    | -    | max    |

---

## Course Context

Built for **Compiler Principles** (编译原理), Nanjing Tech University, Spring 2024.  
Covers: lexical analysis, LL(1) parsing, syntax-directed translation, and intermediate code generation.

---

## License

MIT
