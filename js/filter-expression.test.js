// node --test js/   — the shared cases (also run by the C# evaluator's tests), plus the JS API.
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const FilterExpression = require("./filter-expression.js");

const shared = JSON.parse(fs.readFileSync(path.join(__dirname, "..", "tests", "filter-expression-cases.json"), "utf8"));

test("shared cases match", () => {
    const failures = shared.cases
        .filter(c => FilterExpression.isMatch(shared.data, c.expr, shared.lists) !== c.expected)
        .map(c => `${c.expr} → expected ${c.expected}`);
    assert.deepEqual(failures, []);
});

test("valid shared cases validate", () => {
    const failures = shared.cases
        .filter(c => FilterExpression.validate(c.expr) !== null)
        .map(c => `${c.expr}: ${FilterExpression.validate(c.expr)}`);
    assert.deepEqual(failures, []);
});

test("invalid shared cases don't validate", () => {
    assert.deepEqual(shared.invalid.filter(e => FilterExpression.validate(e) === null), []);
});

test("isMatch throws for bad syntax", () => {
    assert.throws(() => FilterExpression.isMatch({}, ".Plan ="), FilterExpression.FilterExpressionError);
});

test("lists can be a Map and default to none", () => {
    const data = { Country: "nz" };
    assert.equal(FilterExpression.isMatch(data, ".Country @= 'Countries'", new Map([["countries", ["NZ"]]])), true);
    assert.equal(FilterExpression.isMatch(data, ".Country @= 'Countries'"), false);
});

test("referencedLists", () => {
    assert.deepEqual(FilterExpression.referencedLists(".A @= 'Vip' | .B !@= 'vip' | .C @= 'Other'"), ["Vip", "Other"]);
    assert.deepEqual(FilterExpression.referencedLists(".A @= 'Vip"), []);
});

test("numbers read leniently, like .NET", () => {
    const data = { A: "(5)", B: " 7 ", C: "1e3", D: "5-", E: "abc" };
    assert.equal(FilterExpression.isMatch(data, ".A = -5"), true);
    assert.equal(FilterExpression.isMatch(data, ".B = 7"), true);
    assert.equal(FilterExpression.isMatch(data, ".C = 1000"), true);
    assert.equal(FilterExpression.isMatch(data, ".D = -5"), true);
    assert.equal(FilterExpression.isMatch(data, ".E > 1"), true);   // not a number: compared as text ("ABC" > "1")
});
