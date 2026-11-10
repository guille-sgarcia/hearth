/** Raised when a city relationship operation or save is rejected. */
export class CityRelationshipError extends Error {
  readonly code: string

  constructor(code: string, message: string) {
    super(message)
    this.name = 'CityRelationshipError'
    this.code = code
  }
}
