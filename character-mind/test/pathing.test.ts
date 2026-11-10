import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { compileCity, distance, isInsidePlace } from '../src/city.ts';
import { MindInputError } from '../src/errors.ts';
import { findRoute, pointAlong } from '../src/pathing.ts';
import type { CityMap } from '../src/types.ts';
import { ashRow, hasPoint } from './fixture.ts';

describe('pathing across one city', () => {
  it('follows the street around a block instead of cutting through it', () => {
    const city = compileCity(ashRow());
    const route = findRoute(city, { x: 0, z: 6 }, 'market');
    assert.ok(route);
    assert.equal(route.points[0]?.x, 0);
    assert.equal(route.points[0]?.z, 6);
    assert.ok(hasPoint(route.points, 0, -10));
    assert.ok(hasPoint(route.points, 20, -10));
    const straight = distance({ x: 0, z: 6 }, { x: 20, z: -14 });
    assert.ok(route.meters > straight);
    assert.ok(Math.abs(route.meters - 40) < 1e-5);
    const end = route.points[route.points.length - 1];
    assert.ok(end);
    const market = city.places.get('market');
    assert.ok(market);
    assert.equal(isInsidePlace(market, end), true);
    assert.equal(isInsidePlace(market, { x: 0, z: 6 }), false);
  });

  it('gives two homes different routes to the same public shop', () => {
    const city = compileCity(ashRow());
    const fromAsh = findRoute(city, { x: 0, z: 6 }, 'market');
    const fromBirch = findRoute(city, { x: 40, z: 6 }, 'market');
    assert.ok(fromAsh && fromBirch);
    assert.ok(hasPoint(fromAsh.points, 0, 0));
    assert.equal(hasPoint(fromBirch.points, 0, 0), false);
    assert.ok(hasPoint(fromBirch.points, 40, -10));
    assert.equal(fromAsh.destinationId, 'market');
    assert.equal(fromBirch.destinationId, 'market');
  });

  it('walks from one residence to the other along public streets', () => {
    const city = compileCity(ashRow());
    const route = findRoute(city, { x: 0, z: 6 }, 'house-birch');
    assert.ok(route);
    assert.ok(hasPoint(route.points, 0, -10));
    assert.ok(hasPoint(route.points, 20, -10));
    assert.ok(hasPoint(route.points, 40, 0));
    const end = route.points[route.points.length - 1];
    const birch = city.places.get('house-birch');
    assert.ok(end && birch);
    assert.equal(isInsidePlace(birch, end), true);
    assert.equal(isInsidePlace(city.places.get('house-ash')!, { x: 0, z: 6 }), true);
  });

  it('stops at zero length when the person is already inside the place', () => {
    const city = compileCity(ashRow());
    const route = findRoute(city, { x: 0, z: 6 }, 'house-ash');
    assert.ok(route);
    assert.equal(route.meters, 0);
    assert.equal(route.segments.length, 0);
  });

  it('breaks equal-length ties by the smaller node sequence', () => {
    const map: CityMap = {
      places: [{ id: 'hall', name: 'Hall', kind: 'commons', x: 5, z: 5, radius: 1, gateNodeId: 't' }],
      walk: [
        { id: 's', x: 0, z: 0 },
        { id: 'a', x: 5, z: 0 },
        { id: 'b', x: 0, z: 5 },
        { id: 't', x: 5, z: 5 },
      ],
      links: [
        { from: 's', to: 'a', meters: 5 },
        { from: 'a', to: 't', meters: 5 },
        { from: 's', to: 'b', meters: 5 },
        { from: 'b', to: 't', meters: 5 },
      ],
    };
    const route = findRoute(compileCity(map), { x: 0, z: 0 }, 'hall');
    assert.ok(route);
    assert.deepEqual(
      route.points.map((point) => point.x),
      [0, 5, 5],
    );
    assert.deepEqual(
      route.points.map((point) => point.z),
      [0, 0, 5],
    );
  });

  it('honors a one-way street', () => {
    const map: CityMap = {
      places: [
        { id: 'west-house', name: 'West house', kind: 'residence', x: 0, z: 3, radius: 1, gateNodeId: 's' },
        { id: 'east-shop', name: 'East shop', kind: 'shop', x: 10, z: 3, radius: 1, gateNodeId: 't' },
      ],
      walk: [
        { id: 's', x: 0, z: 0 },
        { id: 'a', x: 5, z: 0 },
        { id: 't', x: 10, z: 0 },
      ],
      links: [
        { from: 's', to: 'a', meters: 5 },
        { from: 'a', to: 't', meters: 5 },
      ],
    };
    const city = compileCity(map);
    const going = findRoute(city, { x: 0, z: 3 }, 'east-shop');
    assert.ok(going);
    assert.equal(findRoute(city, { x: 10, z: 3 }, 'west-house'), null);
  });

  it('crosses the open plane when a district has no street graph yet', () => {
    const house = { id: 'cinder-lane-house', name: 'Ellison house on Cinder Lane', kind: 'residence' as const, x: 0, z: 0, radius: 16 };
    const harbor = { id: 'harbor-desk', name: 'Harbor desk', kind: 'workplace' as const, x: 240, z: 60, radius: 8 };
    const city = compileCity({
      places: [
        house,
        harbor,
        { id: 'press-room', name: 'Press room', kind: 'workplace', x: -180, z: 90, radius: 6 },
        { id: 'kiln-market', name: 'Kiln market', kind: 'shop', x: 48, z: -36, radius: 10 },
      ],
      walk: [],
      links: [],
    });
    const route = findRoute(city, { x: 0, z: 0 }, 'harbor-desk');
    assert.ok(route);
    assert.ok(route.meters > 200);
    assert.ok(distance(house, harbor) > house.radius + harbor.radius);
    const end = route.points[route.points.length - 1];
    assert.ok(end);
    assert.equal(isInsidePlace(harbor, end), true);
    assert.equal(isInsidePlace(house, end), false);
  });

  it('interpolates a position along the polyline', () => {
    const city = compileCity(ashRow());
    const route = findRoute(city, { x: 0, z: 6 }, 'market');
    assert.ok(route);
    const mid = pointAlong(route, 3);
    assert.equal(mid.x, 0);
    assert.equal(mid.z, 3);
  });

  it('rejects a lot or a second scene stuffed into the city', () => {
    const tagged = { ...ashRow(), lot: 'house-ash' } as CityMap;
    assert.throws(() => compileCity(tagged), MindInputError);
  });
});
