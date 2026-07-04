# Language Reference

CompilerStudio implements a small imperative language designed to teach compiler construction. Every concept maps directly to a classical compiler phase.

---

## Identifiers

Identifiers are written with **dollar signs** on both sides:

```
$x$   $myVar$   $count$   $result$
```

**Why?** Dollar delimiters make the lexer DFA unambiguous — there is no keyword–identifier conflict, no longest-match ambiguity, and identifier recognition requires exactly one extra DFA state per character. This is a deliberate pedagogical simplification.

Rules:
- Must start with a lowercase letter: `$[a-z][a-z0-9]*$`
- Only lowercase letters and digits inside
- The `$...$` delimiters are part of the token but not the name

---

## Types

Only one type is currently supported:

| Keyword | Meaning |
|---------|---------|
| `int`   | Integer value |

All variables must be declared before use.

---

## Grammar (BNF)

```
<Program>         → <VarDecl> ; <StmtSection>

<VarDecl>         → int <IdentList>
<IdentList>       → <Ident> <IdentListPrime>
<IdentListPrime>  → , <Ident> <IdentListPrime> | ε

<StmtSection>     → <Stmt> ; <StmtSectionPrime>
<StmtSectionPrime>→ <Stmt> ; <StmtSectionPrime> | ε

<Stmt>            → <AssignStmt>
                  | <IfStmt>
                  | <WhileStmt>

<AssignStmt>      → <Ident> = <Expr>

<IfStmt>          → if ( <Cond> ) then <NestedStmt> ; else <NestedStmt>

<WhileStmt>       → while ( <Cond> ) do <NestedStmt>

<NestedStmt>      → <Stmt>
                  | begin <StmtSection> end

<Cond>            → <Expr> <RelOp> <Expr>

<Expr>            → <Term> <ExprPrime>
<ExprPrime>       → + <Term> <ExprPrime>
                  | - <Term> <ExprPrime>
                  | ε

<Term>            → <Factor> <TermPrime>
<TermPrime>       → * <Factor> <TermPrime>
                  | ε

<Factor>          → <Ident> | <Const> | ( <Expr> )

<RelOp>           → > | < | >= | <= | == | !=
```

The grammar is **LL(1)**: every non-terminal has at most one applicable production for any lookahead token. Left recursion in `<Expr>` and `<Term>` is eliminated via the `<ExprPrime>` / `<TermPrime>` tail patterns.

---

## Operators

| Symbol | Category | Precedence |
|--------|----------|------------|
| `*`    | Multiply | High (term) |
| `+`    | Add      | Low (expr) |
| `-`    | Subtract | Low (expr) |
| `>`  `<`  `>=`  `<=`  `==`  `!=` | Relational | Condition only |

Standard left-to-right associativity. Use `( )` to override precedence.

---

## Control Flow

### If-Else

```
if ( <condition> ) then
  <statement>;
else
  <statement>
```

Both branches are **required** — there is no if-without-else.  
Use `begin ... end` for multi-statement branches:

```
if ($x$ > 0) then begin
  $a$ = $x$ + 1;
  $b$ = $x$ - 1;
end else begin
  $a$ = 0;
  $b$ = 0;
end;
```

### While

```
while ( <condition> ) do
  <statement>
```

With a compound body:

```
while ($i$ < 10) do begin
  $sum$ = $sum$ + $i$;
  $i$ = $i$ + 1;
end;
```

---

## Comments

Line comments start with `//`:

```
// this is a comment
$x$ = 5;  // inline comment
```

---

## Intermediate Code (Quadruples)

The compiler produces four-tuple IR: `( op , arg1 , arg2 , result )`

| op   | Meaning |
|------|---------|
| `=`  | Assign: `result = arg1` |
| `+`  | Add: `result = arg1 + arg2` |
| `-`  | Subtract: `result = arg1 - arg2` |
| `*`  | Multiply: `result = arg1 * arg2` |
| `>`  `<`  etc. | Compare: `result = arg1 op arg2` (bool temp) |
| `jnz` | Conditional jump if result is true |
| `j`  | Unconditional jump |

Control-flow targets use **backpatching**: jump destinations are emitted as `0` placeholders and filled in once the branch body is fully parsed.

---

## Full Example

```
int $x$, $y$, $sum$, $i$;
$x$ = 10;
$y$ = 5;
$sum$ = 0;
$i$ = 0;
while ($i$ < 3) do begin
  $sum$ = $sum$ + $x$ - $y$;
  $i$ = $i$ + 1;
end;
```

Produces quads like:

```
(0)  ( <  , $i$ , 3   , T1 )
(1)  ( jnz, T1  , null, 3  )
(2)  ( j  , null, null, 9  )
(3)  ( +  , $sum$, $x$, T2 )
(4)  ( -  , T2  , $y$, T3  )
(5)  ( =  , T3  , null, $sum$ )
(6)  ( +  , $i$ , 1  , T4  )
(7)  ( =  , T4  , null, $i$ )
(8)  ( j  , null, null, 0  )
(9)  ...
```
